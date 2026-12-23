using System.Net;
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
