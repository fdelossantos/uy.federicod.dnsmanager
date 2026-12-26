using CloudFlare.Client.Api.Zones;
using CloudFlare.Client.Api.Zones.DnsRecord;
using CloudFlare.Client.Client.Zones;
using CloudFlare.Client.Enumerators;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using MySqlConnector;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using uy.federicod.dnsmanager.logic.Models;


namespace uy.federicod.dnsmanager.logic
{
    public class Domains
    {
        private readonly Service s;

        public Domains(Service service) { s = service ?? throw new ArgumentNullException(nameof(service)); }

        public List<DomainModel> GetDomains(string AccountId)
        {
            List<DomainModel> results = [];
            string query = "SELECT * FROM Domains WHERE AccountId = @AccountId";

            using MySqlConnection connection = new(s.DBConnString);
            connection.Open();

            using MySqlCommand command = new(query, connection);
            command.Parameters.AddWithValue("AccountId", AccountId);

            using MySqlDataReader reader = command.ExecuteReader();
            while(reader.Read())
            {
                results.Add(new DomainModel()
                {
                    AccountId = AccountId,
                    DelegationType = reader.GetString("DelegationType"),
                    HostedRecordType = reader["HostedRecordType"] == DBNull.Value
                        ? null
                        : reader["HostedRecordType"].ToString(),
                    DomainName = reader.GetString("DomainName"),
                    ZoneId = reader.GetString("ZoneId")
                });

            }
            // Agregar NameServers

            return results;

        }

        public async Task<DomainModel?> GetUserDomainAsync(string domainName, string zoneId, string accountId)
        {
            var domain = await FindRegistrationAsync(domainName, zoneId, accountId);
            if (domain?.DelegationType == "Delegated")
                domain.NameServers = await GetNameServersAsync(domain.DomainName, domain.ZoneId);
            return domain;
        }

        // Check the authenticated owner before reading or changing any DNS data.
        private async Task<DomainModel?> FindRegistrationAsync(string domainName, string zoneId, string accountId)
        {
            if (string.IsNullOrWhiteSpace(accountId) || string.IsNullOrWhiteSpace(domainName))
                return null;

            using var connection = new MySqlConnection(s.DBConnString);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();
            command.CommandText = @"SELECT DomainName, AccountId, DelegationType, HostedRecordType FROM Domains
                                    WHERE DomainName = @DomainName AND ZoneId = @ZoneId AND AccountId = @AccountId";
            command.Parameters.AddWithValue("@DomainName", domainName);
            command.Parameters.AddWithValue("@ZoneId", zoneId);
            command.Parameters.AddWithValue("@AccountId", accountId);
            using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync() ||
                !string.Equals(reader.GetString("DomainName"), domainName, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(reader.GetString("AccountId"), accountId, StringComparison.OrdinalIgnoreCase))
                return null;

            return new DomainModel
            {
                AccountId = accountId,
                ZoneId = zoneId,
                DomainName = reader.GetString("DomainName"),
                DelegationType = reader.GetString("DelegationType"),
                HostedRecordType = reader["HostedRecordType"] as string
            };
        }

        public async Task<(bool Ok, string Message)> CreateAsync(
            DomainRegistrationRequest request,
            AccountModel accountModel)
        {
            AccountModel realAccount = s.GetAccountOrCreate(accountModel.AccountId, accountModel.DisplayName);

            bool isHosted = string.Equals(request.DelegationType, "Hosted", StringComparison.Ordinal);
            bool isDelegated = string.Equals(request.DelegationType, "Delegated", StringComparison.Ordinal);
            if (!isHosted && !isDelegated)
            {
                return (false, "Elegí cómo administrar el DNS.");
            }

            string? normalizedRecordType = null;
            string? normalizedTarget = null;
            if (isHosted)
            {
                if (!HostedRecordRules.TryNormalizeRecordType(request.HostedRecordType, out normalizedRecordType))
                {
                    return (false, "Elegí A o CNAME como registro base.");
                }

                string baseFqdn = $"{request.DomainName}.{request.ZoneName}";
                if (!HostedRecordRules.TryNormalizeTarget(
                        normalizedRecordType,
                        request.HostedTarget,
                        baseFqdn,
                        out normalizedTarget,
                        out var validationError))
                {
                    return (false, validationError);
                }
            }
            else if (request.NameServers.Count == 0 ||
                     request.NameServers.Any(nameserver =>
                         !HostedRecordRules.TryNormalizeHostname(nameserver, out _)))
            {
                return (false, "Ingresá al menos un servidor de nombres válido.");
            }

            DomainModel model = new()
            {
                DomainName = request.DomainName,
                ZoneId = request.ZoneId,
                AccountId = accountModel.AccountId,
                DelegationType = request.DelegationType,
                HostedRecordType = normalizedRecordType,
                NameServers = request.NameServers.ToList()
            };

            if (!AddToDB(model, realAccount))
            {
                return (false, "No se pudo guardar el subdominio.");
            }

            if (isHosted)
            {
                try
                {
                    await RegisterHostedAsync(model, normalizedTarget!);
                    return (true, $"Se creó el registro {normalizedRecordType}.");
                }
                catch (InvalidOperationException)
                {
                    await DeleteDomainRegistrationAsync(model.DomainName, model.ZoneId, model.AccountId);
                    return (false, "No se pudo publicar el registro base. Revisá los datos y la disponibilidad.");
                }
            }

            foreach (var nameserver in request.NameServers)
            {
                var (ok, _) = await AddNameserverAsync(model.DomainName, model.ZoneId, nameserver, model.AccountId);
                if (!ok)
                    return (false, "No se pudo completar la delegación. Revisá los servidores en Mis subdominios antes de volver a intentarlo.");
            }
            return (true, "Delegación creada.");
        }

        private bool AddToDB(DomainModel domainModel, AccountModel accountModel)
        {
            try
            {
                string query = @"INSERT INTO Domains
                    (DomainName, ZoneId, AccountId, DelegationType, HostedRecordType)
                    VALUES (@DomainName, @ZoneId, @AccountId, @DelegationType, @HostedRecordType)";
                using MySqlConnection connection = new(s.DBConnString);
                connection.Open();

                using MySqlCommand command = new(query, connection);
                command.Parameters.AddWithValue("DomainName", domainModel.DomainName);
                command.Parameters.AddWithValue("ZoneId", domainModel.ZoneId);
                command.Parameters.AddWithValue("AccountId", accountModel.AccountId);
                command.Parameters.AddWithValue("DelegationType", domainModel.DelegationType);
                command.Parameters.AddWithValue(
                    "HostedRecordType",
                    (object?)domainModel.HostedRecordType ?? DBNull.Value);

                int result = command.ExecuteNonQuery();

                if(result > 0)
                {
                    return true;
                }
            }
            catch (Exception)
            {
                throw;
            }

            return false;
        }

        private async Task RegisterHostedAsync(DomainModel model, string normalizedTarget)
        {
            NewDnsRecord dnsRecord = HostedRecordRules.BuildBaseRecord(
                model.DomainName,
                model.HostedRecordType!,
                normalizedTarget,
                model.AccountId);

            var cfResult = await s.client.Zones.DnsRecords.AddAsync(model.ZoneId, dnsRecord);
            if (!cfResult.Success)
            {
                throw new InvalidOperationException("Cloudflare rejected the hosted record.");
            }
        }

        public async Task<bool> DeleteUserDomainAsync(string domainName, string zoneId, string zoneName, string accountId)
        {
            if (string.IsNullOrWhiteSpace(domainName)) throw new ArgumentException("domainName required");
            if (string.IsNullOrWhiteSpace(zoneId)) throw new ArgumentException("zoneId required");
            if (string.IsNullOrWhiteSpace(zoneName)) throw new ArgumentException("zoneName required");

            if (await FindRegistrationAsync(domainName, zoneId, accountId) == null)
                return false;

            // 1) List all DNS records (paged) via Cloudflare HTTP API
            string baseFqdn = $"{domainName}.{zoneName}".ToLowerInvariant();

            var matches = new List<(string Id, string Name)>();
            int page = 1;
            const int perPage = 100;

            using (var http = new HttpClient())
            {
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", s.apikey);

                while (true)
                {
                    var url = $"https://api.cloudflare.com/client/v4/zones/{zoneId}/dns_records?page={page}&per_page={perPage}";
                    using var resp = await http.GetAsync(url);
                    resp.EnsureSuccessStatusCode();

                    using var stream = await resp.Content.ReadAsStreamAsync();
                    using var doc = await JsonDocument.ParseAsync(stream);
                    var root = doc.RootElement;

                    // success check
                    if (root.TryGetProperty("success", out var successEl) && !successEl.GetBoolean())
                        throw new Exception("Cloudflare list failed.");

                    // accumulate matches (base + subdomains)
                    if (root.TryGetProperty("result", out var resultArr))
                    {
                        foreach (var r in resultArr.EnumerateArray())
                        {
                            var id = r.GetProperty("id").GetString() ?? "";
                            var name = (r.GetProperty("name").GetString() ?? "").ToLowerInvariant();

                            if (name == baseFqdn || name.EndsWith("." + baseFqdn))
                                matches.Add((id, name));
                        }
                    }

                    // pagination check
                    var ri = root.GetProperty("result_info");
                    int currentPage = ri.GetProperty("page").GetInt32();
                    int per = ri.GetProperty("per_page").GetInt32();
                    int total = ri.GetProperty("total_count").GetInt32();

                    if (currentPage * per >= total) break;
                    page++;
                }

                // 2) Delete all (deepest first)
                foreach (var rec in matches.OrderByDescending(m => m.Name.Length))
                {
                    var delUrl = $"https://api.cloudflare.com/client/v4/zones/{zoneId}/dns_records/{rec.Id}";
                    using var delResp = await http.DeleteAsync(delUrl);
                    // Keep ownership for a retry when a partial deletion fails.
                    if (!delResp.IsSuccessStatusCode)
                        return false;
                }
            }

            // 3) DB cleanup (best-effort)
            await TryDeleteDomainNameserversAsync(domainName, zoneId);
            await TryDeleteRecordsRowAsync(domainName, zoneId);

            // 4) Remove domain registration row
            bool removedFromDB = await DeleteDomainRegistrationAsync(domainName, zoneId, accountId);
            return removedFromDB;
        }

        public async Task<List<string>> GetRecordsAsync(string DomainName, string ZoneId)
        {
            // Get ZoneName
            var zones = await s.GetAvailableZonesByIdAsync();

            List<string> result = [];

            var dnsRecordFilter = new DnsRecordFilter
            {
                Match = CloudFlare.Client.Enumerators.MatchType.All,
                Name = $"{DomainName}.{zones[ZoneId]}",
                
            };
            var record = await s.client.Zones.DnsRecords.GetAsync(ZoneId, dnsRecordFilter);

            foreach (var item in record.Result)
            {
                result.Add(item.Content);
            }

            return result;
        }


        private async Task<List<string>> GetNameServersAsync(string DomainName, string ZoneId)
        {
            // Get ZoneName
            var zones = await s.GetAvailableZonesByIdAsync();

            List<string> result = [];

            var dnsRecordFilter = new DnsRecordFilter
            {
                Match = CloudFlare.Client.Enumerators.MatchType.All,
                Name = $"{DomainName}.{zones[ZoneId]}",
                Type = DnsRecordType.Ns
            };
            var record = await s.client.Zones.DnsRecords.GetAsync(ZoneId, dnsRecordFilter);
            
            foreach (var item in record.Result)
            {
                result.Add(item.Content);
            }

            return result;
        }


        /// <summary>
        /// Adds a NS record for a delegated subdomain in Cloudflare and stores it in DB (best-effort).
        /// </summary>
        public async Task<(bool Success, string Message)> AddNameserverAsync(
            string domainName, string zoneId, string nameserver, string accountId)
        {
            if (string.IsNullOrWhiteSpace(domainName)) return (false, "Falta el subdominio.");
            if (string.IsNullOrWhiteSpace(zoneId)) return (false, "Falta la zona.");
            if (string.IsNullOrWhiteSpace(nameserver)) return (false, "Ingresá un servidor de nombres.");

            var registration = await FindRegistrationAsync(domainName, zoneId, accountId);
            if (registration?.DelegationType != "Delegated")
                return (false, "No se encontró la delegación para esta cuenta.");

            // Normalize NS (Cloudflare Content should not end with '.')
            var nsContent = NormalizeNs(nameserver);

            // Optional: avoid duplicates by checking existing NS
            var existing = await GetNameServersAsync(domainName, zoneId);
            if (existing.Any(x => string.Equals(x.TrimEnd('.'), nsContent, StringComparison.OrdinalIgnoreCase)))
                return (true, "El servidor ya estaba registrado.");

            // Create NS record (same pattern you use in RegisterDelegated)
            var dnsRecord = new NewDnsRecord
            {
                Name = domainName,           // subdomain relative to the zone
                Content = nsContent,         // e.g. ns1.provider.net
                Priority = 0,
                Proxied = false,
                Ttl = 1,                     // Auto
                Type = DnsRecordType.Ns,
                Comment = accountId
            };

            var cfResult = await s.client.Zones.DnsRecords.AddAsync(zoneId, dnsRecord);
            if (!cfResult.Success)
            {
                var err = cfResult.Errors?.FirstOrDefault()?.Message ?? "No se pudo publicar el registro en Cloudflare.";
                return (false, err);
            }

            // Best-effort DB insert (optional). If table doesn't exist, it is safely ignored.
            await TryInsertDomainNameserverAsync(domainName, zoneId, nsContent, accountId);

            return (true, $"Agregaste el servidor {nsContent}.");
        }

        /// <summary>
        /// Removes a NS record for a delegated subdomain in Cloudflare and deletes it from DB (best-effort).
        /// </summary>
        public async Task<(bool Success, string Message)> RemoveNameserverAsync(
            string domainName, string zoneId, string nameserver, string accountId)
        {
            var registration = await FindRegistrationAsync(domainName, zoneId, accountId);
            if (registration?.DelegationType != "Delegated")
                return (false, "No se encontró la delegación para esta cuenta.");

            if (string.IsNullOrWhiteSpace(domainName)) return (false, "Falta el subdominio.");
            if (string.IsNullOrWhiteSpace(zoneId)) return (false, "Falta la zona.");
            if (string.IsNullOrWhiteSpace(nameserver)) return (false, "Ingresá un servidor de nombres.");

            var nsContent = NormalizeNs(nameserver);

            // Build full name (subdomain.zone) using zones lookup
            var zonesById = await s.GetAvailableZonesByIdAsync(); // id -> name
            if (!zonesById.TryGetValue(zoneId, out var zoneName))
                return (false, "La zona no está disponible.");

            // Find NS records for this subdomain
            var filter = new DnsRecordFilter
            {
                Match = CloudFlare.Client.Enumerators.MatchType.All,
                Name = $"{domainName}.{zoneName}",
                Type = DnsRecordType.Ns
            };

            var list = await s.client.Zones.DnsRecords.GetAsync(zoneId, filter);
            var target = list.Result
                             .FirstOrDefault(r => string.Equals(r.Content?.TrimEnd('.'), nsContent, StringComparison.OrdinalIgnoreCase));

            if (target == null)
                return (false, "No se encontró ese servidor.");

            var del = await s.client.Zones.DnsRecords.DeleteAsync(zoneId, target.Id);
            if (!del.Success)
            {
                var err = del.Errors?.FirstOrDefault()?.Message ?? "No se pudo eliminar el registro en Cloudflare.";
                return (false, err);
            }

            // Best-effort DB delete (optional)
            await TryDeleteDomainNameserverAsync(domainName, zoneId, nsContent);

            return (true, $"Quitaste el servidor {nsContent}.");
        }

        // Listar registros del dominio hosted (incluye subdominios debajo)
        public async Task<List<DnsRecordModel>> GetHostedRecordsAsync(string domainName, string zoneId, string accountId)
        {
            var registration = await FindRegistrationAsync(domainName, zoneId, accountId);
            if (registration?.DelegationType != "Hosted")
                return [];
            var zonesById = await s.GetAvailableZonesByIdAsync();
            if (!zonesById.TryGetValue(zoneId, out var zoneName))
                return new List<DnsRecordModel>();

            string baseFqdn = $"{domainName}.{zoneName}".ToLowerInvariant();

            var all = new List<DnsRecordModel>();
            int page = 1;
            const int perPage = 100;

            using var http = new HttpClient();
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", s.apikey);

            while (true)
            {
                var url = $"https://api.cloudflare.com/client/v4/zones/{zoneId}/dns_records?page={page}&per_page={perPage}";
                using var resp = await http.GetAsync(url);
                resp.EnsureSuccessStatusCode();

                using var stream = await resp.Content.ReadAsStreamAsync();
                using var doc = await JsonDocument.ParseAsync(stream);

                var root = doc.RootElement;
                if (!root.TryGetProperty("success", out var successEl) || !successEl.GetBoolean())
                    throw new Exception("Cloudflare list failed.");

                var resultArr = root.GetProperty("result");
                foreach (var r in resultArr.EnumerateArray())
                {
                    var name = r.GetProperty("name").GetString() ?? "";
                    var nameLower = name.ToLowerInvariant();

                    if (nameLower == baseFqdn || nameLower.EndsWith("." + baseFqdn))
                    {
                        var type = r.GetProperty("type").GetString() ?? "";
                        var content = r.GetProperty("content").GetString() ?? "";
                        var id = r.GetProperty("id").GetString() ?? "";

                        bool isBaseRecord = HostedRecordRules.IsBaseRecord(type, nameLower, baseFqdn);

                        all.Add(new DnsRecordModel
                        {
                            Id = id,
                            Type = type,
                            Name = name,
                            Content = content,
                            Priority = type == "MX" && r.TryGetProperty("priority", out var priority)
                                && priority.TryGetInt32(out int value) ? value : null,
                            Deletable = !isBaseRecord,
                            IsBaseRecord = isBaseRecord
                        });
                    }
                }

                var ri = root.GetProperty("result_info");
                int count = ri.GetProperty("count").GetInt32();
                int total = ri.GetProperty("total_count").GetInt32();
                int currentPage = ri.GetProperty("page").GetInt32();
                int per = ri.GetProperty("per_page").GetInt32();

                if (currentPage * per >= total || count < perPage)
                    break;

                page++;
            }

            return all
                .OrderByDescending(x => x.IsBaseRecord)
                .ThenBy(x => x.Type)
                .ThenBy(x => x.Name)
                .ToList();
        }

        // Crear registro Hosted (A, CNAME, TXT, MX)
        public async Task<(bool Ok, string Msg)> CreateHostedRecordAsync(
            string zoneId, string domainName, string type, string inputName, string content, string accountId, string? recordPriority = null)
        {
            if (string.IsNullOrWhiteSpace(zoneId)) return (false, "Falta la zona.");
            if (string.IsNullOrWhiteSpace(domainName)) return (false, "Falta el subdominio.");
            if (string.IsNullOrWhiteSpace(type)) return (false, "Elegí un tipo de registro.");
            if (string.IsNullOrWhiteSpace(inputName)) return (false, "Ingresá el nombre del registro.");
            if (string.IsNullOrWhiteSpace(content)) return (false, "Ingresá el contenido del registro.");

            var zonesById = await s.GetAvailableZonesByIdAsync();
            if (!zonesById.TryGetValue(zoneId, out var zoneName))
                return (false, "La zona no está disponible.");

            string baseFqdn = $"{domainName}.{zoneName}";
            if (!HostedRecordRules.TryNormalizeRecordName(
                    inputName,
                    baseFqdn,
                    zoneName,
                    out var fqdn,
                    out var nameError))
            {
                return (false, nameError);
            }

            if (type.Trim().ToUpperInvariant() is not ("A" or "CNAME" or "TXT" or "MX"))
                return (false, "Elegí A, CNAME, TXT o MX.");
            var cfType = ParseType(type);

            var registration = await FindRegistrationAsync(domainName, zoneId, accountId);
            if (registration?.DelegationType != "Hosted")
                return (false, "No se encontró el subdominio administrado por esta cuenta.");

            bool isBaseName = string.Equals(fqdn, baseFqdn, StringComparison.OrdinalIgnoreCase);
            if (isBaseName && string.Equals(
                    registration.HostedRecordType,
                    HostedRecordRules.CnameType,
                    StringComparison.OrdinalIgnoreCase))
            {
                return (false, "El nombre base usa un CNAME. Creá el registro en un nombre descendiente.");
            }

            // Validaciones básicas según tipo
            if (cfType == DnsRecordType.A &&
                (!System.Net.IPAddress.TryParse(content, out var address) ||
                 address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork))
                return (false, "Ingresá una dirección IPv4 válida para el registro A.");
            if (cfType == DnsRecordType.Cname)
            {
                if (!HostedRecordRules.TryNormalizeTarget("CNAME", content, fqdn, out var normalizedHostname, out var targetError))
                    return (false, targetError);
                content = normalizedHostname;
                // Evitar CNAME en el baseFQDN si ya existe A base (restricción)
                if (isBaseName)
                    return (false, "El nombre base ya tiene un registro A. Usá otro nombre para el CNAME.");
            }

            int priorityValue = 0;
            if (cfType == DnsRecordType.Mx)
            {
                // Parse and validate priority
                if (!int.TryParse(recordPriority ?? "10", out priorityValue) || priorityValue is < 0 or > 65535)
                    return (false, "La prioridad MX debe ser un número entre 0 y 65535.");

                // Normalize MX content (mail exchanger host)
                if (!HostedRecordRules.TryNormalizeHostname(content, out var mailServer))
                    return (false, "Ingresá el nombre DNS completo del servidor de correo.");
                content = mailServer;
            }

            var newRec = new NewDnsRecord
            {
                Name = fqdn,               // FQDN
                Content = cfType == DnsRecordType.Txt ? content : TrimDot(content),
                Type = cfType,
                Proxied = false,
                Ttl = 1,                   // Auto
                Comment = accountId
            };

            if (cfType == DnsRecordType.Mx)
            {
                newRec.Priority = priorityValue;
            }

            var cf = await s.client.Zones.DnsRecords.AddAsync(zoneId, newRec);
            if (!cf.Success)
                return (false, cf.Errors?.FirstOrDefault()?.Message ?? "No se pudo publicar el registro en Cloudflare.");

            // (Opcional) persistir best-effort en Records
            await TryUpsertRecordAsync(domainName, zoneId, accountId, cf.Result);

            return (true, $"Publicaste el registro {type.ToUpperInvariant()}.");
        }

        // Eliminar registro Hosted (protegido: no borra el A base)
        public async Task<(bool Ok, string Msg)> DeleteHostedRecordAsync(
            string zoneId,
            string domainName,
            string recordId,
            string accountId)
        {
            if (string.IsNullOrWhiteSpace(zoneId)) return (false, "Falta la zona.");
            if (string.IsNullOrWhiteSpace(domainName)) return (false, "Falta el subdominio.");
            if (string.IsNullOrWhiteSpace(recordId)) return (false, "Falta identificar el registro.");

            var zonesById = await s.GetAvailableZonesByIdAsync();
            if (!zonesById.TryGetValue(zoneId, out var zoneName))
                return (false, "La zona no está disponible.");

            string baseFqdn = $"{domainName}.{zoneName}".ToLowerInvariant();

            var registration = await FindRegistrationAsync(domainName, zoneId, accountId);
            if (registration?.DelegationType != "Hosted")
                return (false, "No se encontró el subdominio administrado por esta cuenta.");

            var details = await s.client.Zones.DnsRecords.GetDetailsAsync(zoneId, recordId);
            if (!details.Success || details.Result == null)
                return (false, "No se encontró el registro.");

            var rec = details.Result;
            if (!HostedRecordRules.IsWithinDomainTree(rec.Name, baseFqdn))
                return (false, "El registro no pertenece a este subdominio.");

            if (HostedRecordRules.IsBaseRecord(rec.Type.ToString(), rec.Name, baseFqdn))
                return (false, "El registro base no se puede eliminar por separado.");

            var del = await s.client.Zones.DnsRecords.DeleteAsync(zoneId, recordId);
            if (!del.Success)
                return (false, del.Errors?.FirstOrDefault()?.Message ?? "No se pudo eliminar el registro en Cloudflare.");

            await TryDeleteRecordAsync(domainName, zoneId, recordId);

            return (true, "Eliminaste el registro.");
        }

        #region Helpers (privados)

        private static string NormalizeNs(string ns)
        {
            var n = ns.Trim();
            if (n.EndsWith(".")) n = n[..^1];
            return n.ToLowerInvariant();
        }

        private async Task TryInsertDomainNameserverAsync(string domainName, string zoneId, string nameserver, string createdBy)
        {
            try
            {
                using var conn = new MySqlConnection(s.DBConnString);
                await conn.OpenAsync();

                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
INSERT INTO DomainNameservers (DomainName, ZoneId, Nameserver, CreatedBy)
VALUES (@DomainName, @ZoneId, @Nameserver, @CreatedBy)
ON DUPLICATE KEY UPDATE CreatedBy = VALUES(CreatedBy);";
                cmd.Parameters.AddWithValue("@DomainName", domainName);
                cmd.Parameters.AddWithValue("@ZoneId", zoneId);
                cmd.Parameters.AddWithValue("@Nameserver", nameserver + ".");
                cmd.Parameters.AddWithValue("@CreatedBy", (object?)createdBy ?? DBNull.Value);

                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
                // Swallow: table may not exist. Keeping DB logic here
            }
        }

        private async Task TryDeleteDomainNameserverAsync(string domainName, string zoneId, string nameserver)
        {
            try
            {
                using var conn = new MySqlConnection(s.DBConnString);
                await conn.OpenAsync();

                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
DELETE FROM DomainNameservers
WHERE DomainName=@DomainName AND ZoneId=@ZoneId AND Nameserver=@Nameserver;";
                cmd.Parameters.AddWithValue("@DomainName", domainName);
                cmd.Parameters.AddWithValue("@ZoneId", zoneId);
                cmd.Parameters.AddWithValue("@Nameserver", nameserver + ".");

                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
                // Swallow: table may not exist. Keeping DB logic here.
            }
        }

        private static DnsRecordType ParseType(string type)
        {
            return type.Trim().ToUpperInvariant() switch
            {
                "A" => DnsRecordType.A,
                "CNAME" => DnsRecordType.Cname,
                "TXT" => DnsRecordType.Txt,
                "MX" => DnsRecordType.Mx,
                _ => throw new ArgumentException("Unsupported type. Only A, CNAME, TXT, MX are allowed.")
            };
        }

        private static string TrimDot(string host)
        {
            var h = (host ?? "").Trim();
            if (h.EndsWith(".")) h = h[..^1];
            return h;
        }

        private async Task TryUpsertRecordAsync(string domainName, string zoneId, string accountId, CloudFlare.Client.Api.Zones.DnsRecord.DnsRecord r)
        {
            try
            {
                using var conn = new MySqlConnection(s.DBConnString);
                await conn.OpenAsync();

                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
INSERT INTO Records (DomainName, ZoneId, AccountId, RecordContent, Name, Proxied, Type, Comment, CreatedOn, Id, Lockef, ModifiedOn, Proxiable, TTL, ZonaName)
VALUES (@DomainName, @ZoneId, @AccountId, @Content, @Name, @Proxied, @Type, @Comment, @CreatedOn, @Id, NULL, @ModifiedOn, @Proxiable, @Ttl, @ZoneName)
ON DUPLICATE KEY UPDATE
    AccountId = VALUES(AccountId),
    RecordContent = VALUES(RecordContent),
    Name = VALUES(Name),
    Proxied = VALUES(Proxied),
    Type = VALUES(Type),
    Comment = VALUES(Comment),
    ModifiedOn = VALUES(ModifiedOn),
    Id = VALUES(Id),
    Proxiable = VALUES(Proxiable),
    TTL = VALUES(TTL),
    ZonaName = VALUES(ZonaName);";
                cmd.Parameters.AddWithValue("@DomainName", domainName);
                cmd.Parameters.AddWithValue("@ZoneId", zoneId);
                cmd.Parameters.AddWithValue("@AccountId", accountId ?? "");
                cmd.Parameters.AddWithValue("@Content", (r.Content ?? "").ToString());
                cmd.Parameters.AddWithValue("@Name", r.Name ?? "");
                cmd.Parameters.AddWithValue("@Type", r.Type.ToString());
                cmd.Parameters.AddWithValue("@Comment", r.Comment ?? "");
                cmd.Parameters.AddWithValue("@Id", r.Id ?? "");
                cmd.Parameters.AddWithValue("@Ttl", r.Ttl);
                cmd.Parameters.AddWithValue("@Proxied", r.Proxied == true ? "true" : "false");
                cmd.Parameters.AddWithValue("@Proxiable", "true");
                cmd.Parameters.AddWithValue("@ZoneName", (await s.GetAvailableZonesByIdAsync())[zoneId]);
                cmd.Parameters.AddWithValue("@CreatedOn", DateTime.UtcNow.ToString("s"));
                cmd.Parameters.AddWithValue("@ModifiedOn", DateTime.UtcNow.ToString("s"));
                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
                // Ignorar errores de esquema/truncado (la tabla tiene nchar(10))
            }
        }

        private async Task TryDeleteRecordAsync(string domainName, string zoneId, string recordId)
        {
            try
            {
                using var conn = new MySqlConnection(s.DBConnString);
                await conn.OpenAsync();

                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"UPDATE Records SET RecordContent=NULL, Name=NULL, Type=NULL, Comment=NULL, Id=NULL WHERE DomainName=@DomainName AND ZoneId=@ZoneId";
                cmd.Parameters.AddWithValue("@DomainName", domainName);
                cmd.Parameters.AddWithValue("@ZoneId", zoneId);
                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
                // Ignorar si la tabla no encaja
            }
        }

        private async Task<bool> DeleteDomainRegistrationAsync(string domainName, string zoneId, string accountId)
        {
            try
            {
                using var conn = new MySqlConnection(s.DBConnString);
                await conn.OpenAsync();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"DELETE FROM Domains WHERE DomainName=@DomainName AND ZoneId=@ZoneId AND AccountId=@AccountId";
                cmd.Parameters.AddWithValue("@DomainName", domainName);
                cmd.Parameters.AddWithValue("@ZoneId", zoneId);
                cmd.Parameters.AddWithValue("@AccountId", accountId ?? "");
                var rows = await cmd.ExecuteNonQueryAsync();
                return rows > 0;
            }
            catch
            {
                return false;
            }
        }

        private async Task TryDeleteDomainNameserversAsync(string domainName, string zoneId)
        {
            try
            {
                using var conn = new MySqlConnection(s.DBConnString);
                await conn.OpenAsync();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"DELETE FROM DomainNameservers WHERE DomainName=@DomainName AND ZoneId=@ZoneId";
                cmd.Parameters.AddWithValue("@DomainName", domainName);
                cmd.Parameters.AddWithValue("@ZoneId", zoneId);
                await cmd.ExecuteNonQueryAsync();
            }
            catch { /* table may not exist */ }
        }

        private async Task TryDeleteRecordsRowAsync(string domainName, string zoneId)
        {
            try
            {
                using var conn = new MySqlConnection(s.DBConnString);
                await conn.OpenAsync();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"DELETE FROM Records WHERE DomainName=@DomainName AND ZoneId=@ZoneId";
                cmd.Parameters.AddWithValue("@DomainName", domainName);
                cmd.Parameters.AddWithValue("@ZoneId", zoneId);
                await cmd.ExecuteNonQueryAsync();
            }
            catch { /* schema may not match; ignore */ }
        }

        #endregion
    }
}

