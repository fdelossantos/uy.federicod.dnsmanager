using CloudFlare.Client;
using CloudFlare.Client.Api.Zones.DnsRecord;
using CloudFlare.Client.Enumerators;
using System.Collections;
using MySqlConnector;
using System.Text.Json;
using uy.federicod.dnsmanager.logic.Models;

namespace uy.federicod.dnsmanager.logic
{
    public class Service
    {
        public string DBConnString { get; set; }
        public CloudFlareClient client { get; set; }

        public string apikey { get; set; }

        public Service(string username, string apiKey, string dbconnstring)
        {
            client = new CloudFlareClient(apiKey);
            DBConnString = dbconnstring;
            apikey = apiKey;
        }

        public AccountModel GetAccountOrCreate(string AccountId, string DisplayName)
        {
            AccountModel account = new AccountModel();

            string query = "SELECT * FROM Accounts WHERE AccountId = @AccountId";

            using MySqlConnection connection = new(DBConnString);
            connection.Open();

            using (MySqlCommand command = new(query, connection))
            {
                command.Parameters.AddWithValue("AccountId", AccountId);
                using MySqlDataReader reader = command.ExecuteReader();

                while (reader.Read())
                {
                    account.AccountId = reader.GetString("AccountId");
                    account.DisplayName = reader.GetString("DisplayName");
                    account.Created = (DateTime)reader["Created"];
                }
            }

            if (string.IsNullOrEmpty(account.AccountId))
            {
                try
                {
                    DateTime created = DateTime.Now;
                    query = "INSERT INTO Accounts (AccountId, DisplayName, Created) VALUES (@AccountId, @DisplayName, @Created)";
                    using MySqlCommand commandc = new(query, connection);
                    commandc.Parameters.AddWithValue("AccountId", AccountId);
                    commandc.Parameters.AddWithValue("DisplayName", DisplayName);
                    commandc.Parameters.AddWithValue("Created", created);

                    int result = commandc.ExecuteNonQuery();

                    account.Created = created;
                    account.AccountId = AccountId;
                    account.DisplayName = DisplayName;
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                    throw;
                }

            }

            return account;
        }

        public async Task<IDictionary<string, string>> GetAvailableZonesAsync() {
            Dictionary<string, string> zones = [];
            string query = "SELECT ZoneId, ZoneName FROM Zones WHERE Enabled = 1";

            try
            {
                using MySqlConnection connection = new(DBConnString);
                connection.Open();

                using MySqlCommand command = new(query, connection);
                using MySqlDataReader reader = await command.ExecuteReaderAsync();
                while (reader.Read())
                {
                    string zoneName = reader.GetString("ZoneName");
                    string zoneId = reader.GetString("ZoneId");
                    zones.Add(zoneName, zoneId);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"An error occurred: {ex.Message}");
                throw;
            }

            return zones;
        }

        public async Task<IDictionary<string, string>> GetAvailableZonesByIdAsync()
        {
            Dictionary<string, string> zones = [];
            string query = "SELECT ZoneId, ZoneName FROM Zones WHERE Enabled = 1";

            try
            {
                using MySqlConnection connection = new(DBConnString);
                connection.Open();

                using MySqlCommand command = new(query, connection);
                using MySqlDataReader reader = await command.ExecuteReaderAsync();
                while (reader.Read())
                {
                    string zoneName = reader.GetString("ZoneName");
                    string zoneId = reader.GetString("ZoneId");
                    zones.Add(zoneId, zoneName);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"An error occurred: {ex.Message}");
                throw;
            }

            return zones;
        }

        public async Task<SearchModel> SearchDomainAsync(string Subdomain, string ZoneId)
        {
            SearchModel searchModel = new();
            searchModel.Domain = Subdomain;
            CancellationToken ct = default;

            var zone = await client.Zones.GetDetailsAsync(ZoneId, ct);
            if (!zone.Success || zone.Result == null)
                throw new InvalidOperationException("DNS zone could not be verified.");
            searchModel.ZoneName = zone.Result.Name;
            searchModel.ZoneId = ZoneId;

            // Verificar el total de registros DNS con llamada directa a la API
            var totalRecords = await GetTotalRecordsCountAsync(ZoneId);

            // Si ya hay 200 o más registros, marcar como no disponible
            if (totalRecords >= 200)
            {
                searchModel.Available = false;
                searchModel.Message = $"La zona alcanzó su límite de registros ({totalRecords}/200).";
                return searchModel;
            }

            // Do not offer a name when Cloudflare could not verify a record type.
            foreach (var type in new[] { DnsRecordType.A, DnsRecordType.Cname, DnsRecordType.Ns })
            {
                var filter = new DnsRecordFilter
                {
                    Match = CloudFlare.Client.Enumerators.MatchType.All,
                    Name = $"{Subdomain}.{zone.Result.Name}",
                    Type = type
                };
                var records = await client.Zones.DnsRecords.GetAsync(ZoneId, filter);
                if (!records.Success || records.Result == null)
                    throw new InvalidOperationException("DNS availability could not be verified.");

                if (records.Result.Count > 0)
                {
                    searchModel.Message = type == DnsRecordType.Ns
                        ? "El nombre ya está delegado mediante registros NS."
                        : $"Ya existe un registro {type.ToString().ToUpperInvariant()} con este nombre.";
                    return searchModel;
                }
            }

            searchModel.Available = true;
            searchModel.Message = $"Disponible. La zona tiene {totalRecords} de 200 registros.";
            return searchModel;
        }

        private async Task<int> GetTotalRecordsCountAsync(string zoneId)
        {
            using var httpClient = new HttpClient();
            httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {apikey}");
            var url = $"https://api.cloudflare.com/client/v4/zones/{zoneId}/dns_records?per_page=1";
            using var response = JsonDocument.Parse(await httpClient.GetStringAsync(url));
            var root = response.RootElement;
            if (!root.GetProperty("success").GetBoolean())
                throw new InvalidOperationException("DNS zone capacity could not be verified.");

            return root.GetProperty("result_info").GetProperty("total_count").GetInt32();
        }
    }
}
