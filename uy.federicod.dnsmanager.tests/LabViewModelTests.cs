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
        string? command = DomainManagementViewModel.LookupCommand(type, "_Check.Grupo7.Example.");
        Assert.Equal($"nslookup -type={type} _check.grupo7.example.", command);
    }

    [Theory]
    [InlineData("A", "grupo")]
    [InlineData("MX", "equipo.example/path")]
    [InlineData("TXT", "grupo.example otra-palabra")]
    [InlineData("A", "grupo.example\notra-palabra")]
    [InlineData("CNAME", "https://grupo.example")]
    [InlineData("NS", "-grupo.example")]
    [InlineData("TXT +trace", "grupo.example")]
    public void LookupRejectsInvalidQuestions(string type, string name)
    {
        Assert.Null(DomainManagementViewModel.LookupCommand(type, name));
    }
}
