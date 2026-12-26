namespace uy.federicod.dnsmanager.Models;

public sealed record DnsQueryExample(
    string Type, string Title, string Description, string Name, string Value, int? Priority = null)
{
    public string CmdAnswer => Type switch
    {
        "A" => $"Name:    {Name}\nAddress: {Value}",
        "CNAME" => $"{Name}   canonical name = {Value}",
        "TXT" => $"{Name}   text =\n    \"{Value}\"",
        "MX" => $"{Name}   MX preference = {Priority}, mail exchanger = {Value}",
        "NS" => $"{Name}   nameserver = {Value}",
        _ => throw new InvalidOperationException("Unknown DNS record type.")
    };

    private (string Field, string Output) PowerShellData => Type switch
    {
        "A" => ("IPAddress", Value),
        "CNAME" or "NS" => ("NameHost", Value),
        "TXT" => ("Strings", $"{{{Value}}}"),
        "MX" => ("NameExchange", Value),
        _ => throw new InvalidOperationException("Unknown DNS record type.")
    };

    public string PowerShellFields => Type == "MX" ? "Name,NameExchange,Preference" : $"Name,{PowerShellData.Field}";

    public string PowerShellAnswer
    {
        get
        {
            var (field, output) = PowerShellData;
            string answer = $"{"Name".PadRight(field.Length)} : {Name}\n{field} : {output}";
            return Type == "MX" ? $"{answer}\nPreference   : {Priority}" : answer;
        }
    }

    public string DigAnswer => Type switch
    {
        "A" => Value,
        "TXT" => $"\"{Value}\"",
        "MX" => $"{Priority} {Value}.",
        "CNAME" or "NS" => $"{Value}.",
        _ => throw new InvalidOperationException("Unknown DNS record type.")
    };
}
