namespace uy.federicod.dnsmanager.Models;

public sealed class DnsLookupCommands
{
    internal DnsLookupCommands(string type, string name)
    {
        Type = type;
        Name = name;
    }

    public string Type { get; }
    public string Name { get; }
    public string Cmd => $"nslookup -type={Type} {Name}.";
    public string PowerShell => $"Resolve-DnsName -Name {Name}. -Type {Type}";
    public string Dig => $"dig {Name}. {Type} +short";
}
