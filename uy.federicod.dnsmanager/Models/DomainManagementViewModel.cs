using uy.federicod.dnsmanager.logic;
using uy.federicod.dnsmanager.logic.Models;

namespace uy.federicod.dnsmanager.Models;

public sealed class DomainManagementViewModel
{
    public required DomainModel Domain { get; init; }
    public IReadOnlyList<DnsRecordModel> Records { get; init; } = [];
    public string? AttemptedType { get; init; }
    public string? AttemptedName { get; init; }
    public string? AttemptedContent { get; init; }
    public string? AttemptedPriority { get; init; }

    // A command copied into a terminal must contain only one predictable DNS question.
    public static DnsLookupCommands? LookupCommands(string type, string name)
    {
        if (type is not ("A" or "CNAME" or "TXT" or "MX" or "NS") ||
            !HostedRecordRules.TryNormalizeHostname(name, out var hostname))
            return null;

        return new DnsLookupCommands(type, hostname);
    }
}
