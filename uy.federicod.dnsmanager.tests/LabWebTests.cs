using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using System.Net;

namespace uy.federicod.dnsmanager.tests;

public sealed class LabWebTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> factory;

    public LabWebTests(WebApplicationFactory<Program> factory)
    {
        this.factory = factory;
    }

    private HttpClient Client(bool signedIn = false)
    {
        return factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Authentication:Provider", signedIn ? "Test" : "Entra");
            builder.ConfigureTestServices(services =>
            {
                // Exercise the challenge locally without sending any data to Microsoft.
                services.PostConfigure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme,
                    options => options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                        new OpenIdConnectConfiguration { AuthorizationEndpoint = "https://identity.example/authorize" }));
            });
        }).CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://dnsmanager.federicod.com"),
            AllowAutoRedirect = false
        });
    }

    [Fact]
    public async Task HomeIsPublicAndExplainsAllSupportedRecords()
    {
        using var client = Client();
        var html = await client.GetStringAsync("/");
        Assert.Contains("lang=\"es-UY\"", html);
        Assert.Contains("href=\"/Search\"", html);
        Assert.Contains("href=\"/Domain/My\"", html);
        Assert.Contains("Respuesta simulada", html);
        Assert.Contains("id=\"ejercicios\"", html);
        Assert.Equal(5, html.Split("data-answer=\"").Length - 1);
        foreach (var type in new[] { "A", "CNAME", "MX", "TXT", "NS" })
            Assert.Contains($"id=\"example-{type}\"", html);
    }

    [Theory]
    [InlineData("/Search")]
    [InlineData("/Domain/My")]
    [InlineData("/Domain/Manage/grupo7?zonename=tda.lat")]
    public async Task ProtectedPagesChallengeWithTheCanonicalHttpsCallback(string path)
    {
        using var client = Client();
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://dnsmanager.federicod.com" + path);
        request.Headers.Add("X-Forwarded-Proto", "https");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var target = response.Headers.Location!;
        Assert.Equal("identity.example", target.Host);
        Assert.Contains("redirect_uri=https://dnsmanager.federicod.com/signin-oidc", Uri.UnescapeDataString(target.Query));
    }

    [Theory]
    [InlineData("/Search")]
    [InlineData("/Domain/Register")]
    [InlineData("/Domain/AddHostedRecord")]
    [InlineData("/Domain/DeleteHostedRecord")]
    [InlineData("/Domain/AddNameserver")]
    [InlineData("/Domain/RemoveNameserver")]
    [InlineData("/Domain/Delete")]
    public async Task AuthenticatedFormsStillRequireAntiforgeryTokens(string path)
    {
        using var client = Client(signedIn: true);
        using var response = await client.PostAsync(path, new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
