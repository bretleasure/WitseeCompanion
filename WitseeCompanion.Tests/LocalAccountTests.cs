using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using WitseeCompanion.Web.Data;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests : IDisposable
{
    private const string Password = "testonly";
    private readonly DirectoryInfo _storage = Directory.CreateTempSubdirectory("witsee-account-tests-");

    [Fact]
    public async Task FreshInstanceRedirectsToAdministratorFormAndRejectsASevenCharacterPassword()
    {
        using var app = new AccountApp(_storage.FullName);
        using var client = CreateClient(app);

        using var challenge = await client.GetAsync("/");
        Assert.StartsWith("/Account/Login", GetLocalRedirect(challenge));

        using var login = await client.GetAsync(GetLocalRedirect(challenge));
        Assert.Equal("/Setup", GetLocalRedirect(login));

        var token = await ReadFormTokenAsync(client, "/Setup");
        using var rejected = await SubmitSetupAsync(client, token, "admin", "test123");
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var setup = await rejected.Content.ReadAsStringAsync();
        Assert.Contains("name=\"Input.UserName\"", setup);
        Assert.Contains("name=\"Input.Password\"", setup);
        Assert.Contains("minimum length of 8", setup);
    }

    [Fact]
    public async Task FailedSetupCanBeRetriedAndConcurrentRequestsCreateOnlyOneAdministrator()
    {
        using (var app = new AccountApp(_storage.FullName))
        {
            using var first = CreateClient(app);
            using var second = CreateClient(app);
            var firstToken = await ReadFormTokenAsync(first, "/Setup");
            var secondToken = await ReadFormTokenAsync(second, "/Setup");

            using var missingToken = await SubmitSetupAsync(first, null, "noToken");
            Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);

            using var invalidUser = await SubmitSetupAsync(first, firstToken, "invalid!");
            Assert.Equal(HttpStatusCode.OK, invalidUser.StatusCode);
            Assert.Contains("is invalid, can only contain", await invalidUser.Content.ReadAsStringAsync());

            await using (var scope = app.Services.CreateAsyncScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
                Assert.False(await database.SetupStates.AnyAsync());
                Assert.False(await database.Roles.AnyAsync());
                Assert.False(await database.Users.AnyAsync());
            }

            var setupAttempts = await Task.WhenAll(
                SubmitSetupAsync(first, firstToken, "adminOne"),
                SubmitSetupAsync(second, secondToken, "adminTwo"));

            foreach (var response in setupAttempts)
            {
                using (response)
                {
                    Assert.Equal("/Account/Login", GetLocalRedirect(response));
                }
            }

            using var closedSubmission = await SubmitSetupAsync(first, firstToken, "lateAdmin");
            Assert.Equal("/Account/Login", GetLocalRedirect(closedSubmission));

            using var throttled = await SubmitSetupAsync(first, firstToken, "extraAttempt");
            Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        }

        using var restarted = new AccountApp(_storage.FullName);
        using var visitor = CreateClient(restarted);
        using var closed = await visitor.GetAsync("/Setup");
        Assert.Equal("/Account/Login", GetLocalRedirect(closed));

        await using var restartedScope = restarted.Services.CreateAsyncScope();
        var persisted = restartedScope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        Assert.Equal(SetupState.SingletonId, (await persisted.SetupStates.SingleAsync()).Id);
        var admin = await persisted.Users.SingleAsync();
        Assert.NotNull(admin.PasswordHash);
        Assert.NotEqual(Password, admin.PasswordHash);
        var users = restartedScope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        Assert.True(await users.IsInRoleAsync(admin, "Administrator"));
    }

    [Fact]
    public async Task LocalSignInProtectsAdminRoutesAndOnlyHonorsLocalRedirects()
    {
        using var app = new AccountApp(_storage.FullName);
        using var admin = CreateClient(app);
        using var anonymous = CreateClient(app);
        using var member = CreateClient(app);

        var setupToken = await ReadFormTokenAsync(admin, "/Setup");
        using var setup = await SubmitSetupAsync(admin, setupToken, "localAdmin");
        Assert.Equal("/Account/Login", GetLocalRedirect(setup));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var result = await users.CreateAsync(new IdentityUser("member"), Password);
            Assert.True(result.Succeeded);
        }

        using var anonymousAdmin = await anonymous.GetAsync("/Admin");
        Assert.StartsWith("/Account/Login", GetLocalRedirect(anonymousAdmin));

        using var adminLogin = await SignInAsync(admin, "localAdmin", "/Admin");
        Assert.Equal("/Admin", GetLocalRedirect(adminLogin));
        Assert.Contains(adminLogin.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith("WitseeCompanion.Session=", StringComparison.Ordinal) &&
            value.Contains("; secure", StringComparison.OrdinalIgnoreCase) &&
            value.Contains("; httponly", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("OpenID Connect settings", await admin.GetStringAsync("/Admin"));

        using var memberLogin = await SignInAsync(member, "member", "https://example.org/");
        Assert.Equal("/", GetLocalRedirect(memberLogin));
        using var denied = await member.GetAsync("/Admin");
        using var deniedPage = await member.GetAsync(GetLocalRedirect(denied));
        Assert.Equal(HttpStatusCode.Forbidden, deniedPage.StatusCode);

        using var noLogoutToken = await admin.PostAsync("/Account/Logout", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, noLogoutToken.StatusCode);
        var signOutToken = await ReadFormTokenAsync(admin, "/");
        using var signedOut = await admin.PostAsync("/Account/Logout",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = signOutToken }));
        Assert.Equal("/Account/Login", GetLocalRedirect(signedOut));
        using var signedOutAdmin = await admin.GetAsync("/Admin");
        Assert.StartsWith("/Account/Login", GetLocalRedirect(signedOutAdmin));
    }

    private static HttpClient CreateClient(AccountApp app)
    {
        return app.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
    }

    private static string GetLocalRedirect(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var target = new Uri(new Uri("https://localhost"), response.Headers.Location);
        Assert.Equal("localhost", target.Host);
        return target.PathAndQuery;
    }

    private static async Task<string> ReadFormTokenAsync(HttpClient client, string page)
    {
        var html = await client.GetStringAsync(page);
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(token.Success, $"The {page} form did not include an antiforgery token.");
        return WebUtility.HtmlDecode(token.Groups[1].Value);
    }

    private static Task<HttpResponseMessage> SubmitSetupAsync(
        HttpClient client, string? token, string userName, string password = Password)
    {
        var fields = new Dictionary<string, string>
        {
            ["Input.UserName"] = userName,
            ["Input.Password"] = password,
            ["Input.ConfirmPassword"] = password
        };

        if (token is not null)
        {
            fields["__RequestVerificationToken"] = token;
        }

        return client.PostAsync("/Setup", new FormUrlEncodedContent(fields));
    }

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client, string userName, string returnUrl)
    {
        var token = await ReadFormTokenAsync(client, "/Account/Login");
        return await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Input.UserName"] = userName,
            ["Input.Password"] = Password,
            ["returnUrl"] = returnUrl
        }));
    }

    public void Dispose()
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_storage.FullName, "witsee-companion.db")
        }.ToString();
        using var connection = new SqliteConnection(connectionString);
        SqliteConnection.ClearPool(connection);
        _storage.Delete(recursive: true);
    }

    private sealed class AccountApp(
        string dataDirectory,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? witseeTransport = null,
        bool? showThrowVisualizationPreviews = null, int? syncIntervalMinutes = 0,
        Action<IWebHostBuilder>? configure = null, IReadOnlyDictionary<string, string?>? hostSettings = null)
        : WebApplicationFactory<CompanionDbContext>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            if (witseeTransport is not null)
            {
                builder.ConfigureServices(services =>
                    services.AddSingleton<IHttpMessageHandlerBuilderFilter>(new WitseeTransportOverride(witseeTransport)));
            }

            configure?.Invoke(builder);
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            var settings = new Dictionary<string, string?>
            {
                ["Storage:DataDirectory"] = dataDirectory,
                ["Archive:SyncIntervalMinutes"] = syncIntervalMinutes?.ToString(System.Globalization.CultureInfo.InvariantCulture)
            };
            if (showThrowVisualizationPreviews is { } enabled)
            {
                settings["Features:ThrowVisualizationPreviews"] = enabled.ToString();
            }

            builder.ConfigureHostConfiguration(configuration =>
            {
                configuration.AddInMemoryCollection(settings);
                if (hostSettings is not null)
                {
                    configuration.AddInMemoryCollection(hostSettings);
                }
            });
            return base.CreateHost(builder);
        }
    }
}
