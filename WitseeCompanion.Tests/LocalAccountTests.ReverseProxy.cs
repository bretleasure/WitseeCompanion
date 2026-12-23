using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    [Theory]
    [InlineData("192.0.2.10", "https", null)]
    [InlineData("192.0.2.11", "http", null)]
    [InlineData("192.0.2.10", "https", "CF-Connecting-IP")]
    public async Task TheConfiguredProxyCanForwardThePublicScheme(string peer, string expectedScheme, string? clientHeader)
    {
        using var app = new AccountApp(_storage.FullName, configure: builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Proxy:KnownProxies:0"] = "192.0.2.10",
                    ["Proxy:ForwardedForHeaderName"] = clientHeader,
                    ["Oidc:PublicBaseUrl"] = null
                }));
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(
                new ProxyPeerStartupFilter(IPAddress.Parse(peer))));
        });

        using var admin = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("http://companion.example.test")
        });
        await CreateAndSignInAdminAsync(admin);

        using var request = new HttpRequestMessage(HttpMethod.Get, ProviderPage);
        if (clientHeader is null)
        {
            request.Headers.Add("X-Forwarded-For", "198.51.100.20");
        }
        else
        {
            request.Headers.Add("X-Forwarded-For", "203.0.113.50, 198.51.100.20");
            request.Headers.Add(clientHeader, "198.51.100.20");
        }
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-Host", "other.example.test");
        using var response = await admin.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"name=\"Input.PublicBaseUrl\" value=\"{expectedScheme}://companion.example.test\"",
            await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HttpOriginSupportsSetupAndSignIn(bool allowPrivateHttp)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Companion test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var certificatePath = Path.Combine(_storage.FullName, "keys.pfx");
        await File.WriteAllBytesAsync(certificatePath, certificate.Export(X509ContentType.Pkcs12));

        using var app = new AccountApp(_storage.FullName, configure: builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, HttpOriginStartupFilter>());
        }, hostSettings: new Dictionary<string, string?>
        {
            ["Storage:KeyProtectionCertificatePath"] = certificatePath,
            ["Hosting:AllowHttp"] = allowPrivateHttp.ToString()
        });
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri(allowPrivateHttp ? "http://localhost" : "https://localhost")
        });

        using var challenge = await client.GetAsync("/");
        Assert.StartsWith("/Account/Login", GetLocalRedirect(challenge));
        Assert.False(challenge.Headers.Location!.IsAbsoluteUri);

        using var setup = await client.GetAsync("/Setup");
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        Assert.Equal(!allowPrivateHttp, Assert.Single(setup.Headers.GetValues("Set-Cookie"))
            .Contains("; secure", StringComparison.OrdinalIgnoreCase));

        var token = await ReadFormTokenAsync(client, "/Setup");
        using var created = await SubmitSetupAsync(client, token, "proxy-admin");
        Assert.Equal("/Account/Login", GetLocalRedirect(created));

        using var login = await SignInAsync(client, "proxy-admin", "/");
        Assert.Equal("/", GetLocalRedirect(login));
        var session = Assert.Single(login.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith("WitseeCompanion.Session=", StringComparison.Ordinal));
        Assert.Equal(!allowPrivateHttp, session.Contains("; secure", StringComparison.OrdinalIgnoreCase));

        using var authenticated = await client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.OK, authenticated.StatusCode);
    }

    private sealed class HttpOriginStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Request.Scheme = "http";
                return nextMiddleware();
            });
            next(app);
        };
    }

    private sealed class ProxyPeerStartupFilter(IPAddress peer) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = peer;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
