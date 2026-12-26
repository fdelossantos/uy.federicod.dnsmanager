using System.Net;
using System.Net.Sockets;
using CloudFlare.Client.Api.Zones.DnsRecord;
using CloudFlare.Client.Enumerators;

namespace uy.federicod.dnsmanager.logic;

public static class HostedRecordRules
{
    public const string AddressType = "A";
    public const string CnameType = "CNAME";

    public static bool TryNormalizeRecordType(string? value, out string normalizedType)
    {
        normalizedType = (value ?? string.Empty).Trim().ToUpperInvariant();
        return normalizedType is AddressType or CnameType;
    }

    public static bool TryNormalizeTarget(
        string? recordType,
        string? value,
        string baseFqdn,
        out string normalizedTarget,
        out string errorMessage)
    {
        normalizedTarget = string.Empty;

        if (!TryNormalizeRecordType(recordType, out var normalizedType))
        {
            errorMessage = "Elegí A o CNAME como registro base.";
            return false;
        }

        if (normalizedType == AddressType)
        {
            if (!IPAddress.TryParse(value?.Trim(), out var address) ||
                address.AddressFamily != AddressFamily.InterNetwork)
            {
                errorMessage = "Ingresá una dirección IPv4 válida para el registro A.";
                return false;
            }

            normalizedTarget = address.ToString();
            errorMessage = string.Empty;
            return true;
        }

        if (!TryNormalizeHostname(value, out normalizedTarget))
        {
            errorMessage = "Ingresá un nombre DNS completo, sin protocolo, puerto ni ruta.";
            return false;
        }

        if (string.Equals(normalizedTarget, TrimTrailingDot(baseFqdn), StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = "Un CNAME no puede apuntar a su propio nombre.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    public static bool TryNormalizeHostname(string? value, out string normalizedHostname)
    {
        normalizedHostname = TrimTrailingDot(value).ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(normalizedHostname) ||
            normalizedHostname.Length > 253 ||
            !normalizedHostname.Contains('.') ||
            normalizedHostname.Any(character => character > 127) ||
            IPAddress.TryParse(normalizedHostname, out _))
        {
            return false;
        }

        var labels = normalizedHostname.Split('.');
        return labels.All(label =>
            label.Length is >= 1 and <= 63 &&
            IsDnsLabelEdge(label[0]) &&
            IsDnsLabelEdge(label[^1]) &&
            label.All(character =>
                char.IsLetterOrDigit(character) || character is '-' or '_'));
    }

    public static bool TryNormalizeRecordName(
        string? value,
        string baseFqdn,
        string zoneName,
        out string normalizedName,
        out string errorMessage)
    {
        normalizedName = string.Empty;
        string normalizedBase = TrimTrailingDot(baseFqdn).ToLowerInvariant();
        string normalizedZone = TrimTrailingDot(zoneName).ToLowerInvariant();
        string input = TrimTrailingDot(value).ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(input))
        {
            errorMessage = "Ingresá el nombre del registro.";
            return false;
        }

        if (input == "@")
        {
            normalizedName = normalizedBase;
        }
        else if (string.Equals(input, normalizedBase, StringComparison.OrdinalIgnoreCase) ||
                 input.EndsWith($".{normalizedBase}", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(input, normalizedZone, StringComparison.OrdinalIgnoreCase) ||
                 input.EndsWith($".{normalizedZone}", StringComparison.OrdinalIgnoreCase))
        {
            normalizedName = input;
        }
        else
        {
            string baseLabel = normalizedBase.EndsWith($".{normalizedZone}", StringComparison.OrdinalIgnoreCase)
                ? normalizedBase[..^(normalizedZone.Length + 1)]
                : normalizedBase;

            normalizedName = string.Equals(input, baseLabel, StringComparison.OrdinalIgnoreCase) ||
                             input.EndsWith($".{baseLabel}", StringComparison.OrdinalIgnoreCase)
                ? $"{input}.{normalizedZone}"
                : $"{input}.{normalizedBase}";
        }

        if (!TryNormalizeHostname(normalizedName, out normalizedName))
        {
            errorMessage = "Usá letras sin tilde, números, guiones, guiones bajos y puntos para el nombre DNS.";
            return false;
        }

        if (!IsWithinDomainTree(normalizedName, normalizedBase))
        {
            errorMessage = "El registro debe pertenecer a tu subdominio o a uno de sus descendientes.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    public static bool IsBaseRecord(string? recordType, string? recordName, string baseFqdn)
    {
        return TryNormalizeRecordType(recordType, out _) &&
               string.Equals(
                   TrimTrailingDot(recordName),
                   TrimTrailingDot(baseFqdn),
                   StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsWithinDomainTree(string? recordName, string baseFqdn)
    {
        string normalizedName = TrimTrailingDot(recordName);
        string normalizedBase = TrimTrailingDot(baseFqdn);
        return string.Equals(normalizedName, normalizedBase, StringComparison.OrdinalIgnoreCase) ||
               normalizedName.EndsWith($".{normalizedBase}", StringComparison.OrdinalIgnoreCase);
    }

    public static NewDnsRecord BuildBaseRecord(
        string domainName,
        string recordType,
        string normalizedTarget,
        string accountId)
    {
        if (!TryNormalizeRecordType(recordType, out var normalizedType))
        {
            throw new ArgumentException("Unsupported hosted record type.", nameof(recordType));
        }

        return new NewDnsRecord
        {
            Name = domainName,
            Content = normalizedTarget,
            Priority = 0,
            Proxied = false,
            Ttl = 1,
            Type = normalizedType == AddressType ? DnsRecordType.A : DnsRecordType.Cname,
            Comment = accountId
        };
    }

    private static string TrimTrailingDot(string? value)
    {
        return (value ?? string.Empty).Trim().TrimEnd('.');
    }

    private static bool IsDnsLabelEdge(char character)
    {
        return char.IsLetterOrDigit(character) || character == '_';
    }
}
