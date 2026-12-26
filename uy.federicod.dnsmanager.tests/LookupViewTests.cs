using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using uy.federicod.dnsmanager.logic.Models;
using uy.federicod.dnsmanager.Models;

namespace uy.federicod.dnsmanager.tests;

public sealed class LookupViewTests(LookupViewFactory factory) : IClassFixture<LookupViewFactory>
{
    [Fact]
    public async Task MyOffersBaseLookupsOnlyForEnabledZones()
    {
        string html = await Page("/Domain/My", 3);
        AssertLookup(html, "A", "grupo7.example");
        AssertLookup(html, "CNAME", "alias.example");
        AssertLookup(html, "NS", "delegado.example");
    }

    [Fact]
    public async Task HostedRecordsOfferTheirOwnQueriesAcrossPages()
    {
        string html = await Page("/Domain/Manage/grupo7?zonename=example", 12);
        AssertLookup(html, "A", "grupo7.example");
        AssertLookup(html, "CNAME", "www.grupo7.example");
        AssertLookup(html, "TXT", "_prueba.grupo7.example");
        AssertLookup(html, "MX", "grupo7.example");
        for (int i = 1; i <= 8; i++)
            AssertLookup(html, "A", $"web{i}.grupo7.example");
    }

    [Fact]
    public async Task DelegationOffersOneLookupForTheWholeNameserverSet()
    {
        string html = await Page("/Domain/Manage/delegado?zonename=example", 1);
        AssertLookup(html, "NS", "delegado.example");
    }

    [Fact]
    public async Task InvalidRecordsOfferNoCommand()
    {
        string html = await Page("/Domain/Manage/invalid?zonename=example", 0);
        Assert.Contains("AAAA", html);
        Assert.DoesNotContain("data-command=", html);
    }

    private async Task<string> Page(string path, int count)
    {
        using var client = factory.CreateClient();
        string html = WebUtility.HtmlDecode(await client.GetStringAsync(path));
        var controls = html.Split("data-query-copy")[1..];
        Assert.Equal(count, controls.Length);
        Assert.All(controls, control =>
        {
            Assert.Contains("value=\"cmd\">Windows CMD</option>", control);
            Assert.Contains("value=\"powershell\">PowerShell</option>", control);
            Assert.Contains("value=\"mac\">Mac</option>", control);
            Assert.Contains("value=\"linux\">Linux</option>", control);
        });
        return html;
    }

    private static void AssertLookup(string html, string type, string name)
    {
        Assert.Contains($"data-command=\"cmd\">nslookup -type={type} {name}.</code>", html);
        Assert.Contains($"data-command=\"powershell\">Resolve-DnsName -Name {name}. -Type {type}</code>", html);
        Assert.Contains($"data-command=\"dig\">dig {name}. {type} +short</code>", html);
    }
}

// Supply the models before controller activation so the real Razor views run without DNS or database access.
public sealed class LookupViewFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ClientOptions.BaseAddress = new Uri("https://dnsmanager.federicod.com");
        ClientOptions.AllowAutoRedirect = false;
        builder.UseEnvironment("Production").UseSetting("Authentication:Provider", "Test");
        builder.ConfigureTestServices(services => services.Configure<MvcOptions>(
            options => options.Filters.Add(new SampleViews())));
    }

    private sealed class SampleViews : IAsyncResourceFilter
    {
        public Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
        {
            var hosted = new DomainModel { DomainName = "grupo7", ZoneName = "example", HostedRecordType = "A" };
            var delegated = new DomainModel
            {
                DomainName = "delegado", ZoneName = "example", DelegationType = "Delegated",
                NameServers = ["ns1.proveedor.example", "ns2.proveedor.example"]
            };
            var route = context.RouteData.Values;
            object model = (route["action"], route["id"]) switch
            {
                ("My", _) => new List<DomainModel>
                {
                    hosted, new() { DomainName = "alias", ZoneName = "example", HostedRecordType = "CNAME" },
                    delegated, new() { DomainName = "inactivo" }
                },
                ("Manage", "delegado") => new DomainManagementViewModel { Domain = delegated },
                ("Manage", "grupo7") => new DomainManagementViewModel
                {
                    Domain = hosted,
                    Records = [
                        new() { Type = "A", Name = "grupo7.example", Content = "192.0.2.10", IsBaseRecord = true },
                        new() { Type = "CNAME", Name = "www.grupo7.example", Content = "grupo7.example", Deletable = true },
                        new() { Type = "TXT", Name = "_prueba.grupo7.example", Content = "hola-dns", Deletable = true },
                        new() { Type = "MX", Name = "grupo7.example", Content = "correo.example", Priority = 10, Deletable = true },
                        .. Enumerable.Range(1, 8).Select(i => new DnsRecordModel
                        {
                            Type = "A", Name = $"web{i}.grupo7.example", Content = $"192.0.2.{i}", Deletable = true
                        })
                    ]
                },
                ("Manage", "invalid") => new DomainManagementViewModel
                {
                    Domain = new() { DomainName = "invalid", ZoneName = "example" },
                    Records = [new() { Type = "AAAA", Name = "invalid.example" }, new() { Type = "A", Name = "bad name.example" }]
                },
                _ => throw new InvalidOperationException("Unexpected test route.")
            };
            context.Result = new ViewResult
            {
                ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), context.ModelState) { Model = model }
            };
            return Task.CompletedTask;
        }
    }
}
