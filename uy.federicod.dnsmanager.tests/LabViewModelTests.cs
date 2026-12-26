using System.ComponentModel.DataAnnotations;
using uy.federicod.dnsmanager.Models;

namespace uy.federicod.dnsmanager.tests;

public class LabViewModelTests
{
    [Fact]
    public void SearchTrimsAndNormalizesOneLabel()
    {
        var model = new SearchViewModel { Domain = "  Grupo-7  " };
        Assert.Equal("grupo-7", model.Domain);
        Assert.True(Validator.TryValidateObject(model, new(model), null, true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("uno.dos")]
    [InlineData("-grupo")]
    [InlineData("grupo-")]
    [InlineData("grupo 1")]
    [InlineData("_token")]
    [InlineData("árbol")]
    [InlineData("abcdefghijklmnopabcdefghijklmnopabcdefghijklmnopabcdefghijklmnop")]
    public void SearchAndRegistrationRejectTheSameInvalidLabel(string label)
    {
        var search = new SearchViewModel { Domain = label };
        Assert.False(Validator.TryValidateObject(search, new(search), null, true));

        var registration = new DomainRegistrationViewModel
        {
            DomainName = label,
            ZoneName = "tda.lat",
            HostedTarget = "192.0.2.1"
        };
        Assert.False(Validator.TryValidateObject(registration, new(registration), null, true));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("CNAME")]
    [InlineData("TXT")]
    [InlineData("MX")]
    [InlineData("NS")]
    public void LookupUsesAnAbsoluteNameAndOnlyTheQuestion(string type)
    {
        var commands = DomainManagementViewModel.LookupCommands(type, "_Check.Grupo7.Example.");
        Assert.NotNull(commands);
        Assert.Equal(type, commands.Type);
        Assert.Equal("_check.grupo7.example", commands.Name);
        Assert.Equal($"nslookup -type={type} _check.grupo7.example.", commands.Cmd);
        Assert.Equal($"Resolve-DnsName -Name _check.grupo7.example. -Type {type}", commands.PowerShell);
        Assert.Equal($"dig _check.grupo7.example. {type} +short", commands.Dig);
    }

    [Fact]
    public void LookupAddsATrailingDotWhenMissing()
    {
        var commands = DomainManagementViewModel.LookupCommands("NS", "grupo-7.example");
        Assert.NotNull(commands);
        Assert.Equal("nslookup -type=NS grupo-7.example.", commands.Cmd);
        Assert.Equal("Resolve-DnsName -Name grupo-7.example. -Type NS", commands.PowerShell);
        Assert.Equal("dig grupo-7.example. NS +short", commands.Dig);
    }

    [Theory]
    [InlineData("A", "grupo")]
    [InlineData("MX", "equipo.example/path")]
    [InlineData("TXT", "grupo.example otra-palabra")]
    [InlineData("A", "grupo.example\notra-palabra")]
    [InlineData("CNAME", "https://grupo.example")]
    [InlineData("NS", "-grupo.example")]
    [InlineData("TXT +trace", "grupo.example")]
    [InlineData("AAAA", "grupo.example")]
    [InlineData("A", "192.0.2.10")]
    [InlineData("TXT", "grupo.example&otra")]
    [InlineData("CNAME", "grupo.example;otra")]
    [InlineData("MX", "grupo.example|otra")]
    [InlineData("NS", "grupo.example$(otra)")]
    public void LookupRejectsInvalidQuestions(string type, string name)
    {
        Assert.Null(DomainManagementViewModel.LookupCommands(type, name));
    }
}
