using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using uy.federicod.dnsmanager.logic;

namespace uy.federicod.dnsmanager.Models;

public sealed class DomainRegistrationViewModel : IValidatableObject
{
    [Required(ErrorMessage = "Falta el nombre del subdominio.")]
    [RegularExpression(SearchViewModel.LabelPattern, ErrorMessage = SearchViewModel.LabelError)]
    public string DomainName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Falta la zona.")]
    public string ZoneName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Elegí quién administrará el DNS.")]
    public string DelegationType { get; set; } = "Hosted";

    public string HostedRecordType { get; set; } = HostedRecordRules.AddressType;

    public string? HostedTarget { get; set; }

    public string? Nameservers { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DelegationType == "Hosted")
        {
            if (!HostedRecordRules.TryNormalizeRecordType(HostedRecordType, out var normalizedType))
            {
                yield return new ValidationResult(
                    "Elegí A o CNAME como registro base.",
                    [nameof(HostedRecordType)]);
                yield break;
            }

            string baseFqdn = $"{DomainName}.{ZoneName}";
            if (!HostedRecordRules.TryNormalizeTarget(
                    normalizedType,
                    HostedTarget,
                    baseFqdn,
                    out _,
                    out var errorMessage))
            {
                yield return new ValidationResult(errorMessage, [nameof(HostedTarget)]);
            }

            yield break;
        }

        if (DelegationType == "Delegated")
        {
            var nameservers = GetNormalizedNameservers();
            if (nameservers.Count == 0)
            {
                yield return new ValidationResult(
                    "Ingresá el nombre completo de al menos un servidor DNS.",
                    [nameof(Nameservers)]);
                yield break;
            }

            var invalidNameservers = nameservers
                .Where(nameserver => !HostedRecordRules.TryNormalizeHostname(nameserver, out _))
                .ToList();
            if (invalidNameservers.Count > 0)
            {
                yield return new ValidationResult(
                    $"Revisá los nombres de estos servidores. {string.Join(", ", invalidNameservers)}.",
                    [nameof(Nameservers)]);
            }

            yield break;
        }

        yield return new ValidationResult(
            "Elegí quién administrará el DNS.",
            [nameof(DelegationType)]);
    }

    public IReadOnlyList<string> GetNormalizedNameservers()
    {
        return Regex.Split(Nameservers ?? string.Empty, @"[,;\s]+")
            .Select(value => value.Trim().TrimEnd('.').ToLowerInvariant())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
