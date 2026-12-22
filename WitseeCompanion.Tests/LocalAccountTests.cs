using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WitseeCompanion.Web.Data;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed class LocalAccountTests : IDisposable
{
    private const string SetupSecret = "test-only-bootstrap-secret";
    private const string Password = "a test-only administrator passphrase";
    private readonly DirectoryInfo _storage = Directory.CreateTempSubdirectory("witsee-account-tests-");

    [Fact]
    public async Task FreshInstanceWithoutSetupSecretShowsOperatorInstructions()
    {
        using var app = new AccountApp(_storage.FullName, string.Empty);
        using var client = CreateClient(app);

        using var challenge = await client.GetAsync("/");
        Assert.StartsWith("/Account/Login", GetLocalRedirect(challenge));

        using var login = await client.GetAsync(GetLocalRedirect(challenge));
        Assert.Equal("/Setup", GetLocalRedirect(login));

        var setup = await client.GetStringAsync("/Setup");
        Assert.Contains("Setup__Secret", setup);
        Assert.DoesNotContain("<form", setup);
    }

    [Fact]
    public async Task FailedSetupCanBeRetriedAndConcurrentRequestsCreateOnlyOneAdministrator()
    {
        using (var app = new AccountApp(_storage.FullName, SetupSecret))
        {
            using var first = CreateClient(app);
            using var second = CreateClient(app);
            var firstToken = await ReadFormTokenAsync(first, "/Setup");
            var secondToken = await ReadFormTokenAsync(second, "/Setup");

            using var missingToken = await SubmitSetupAsync(first, null, "noToken", SetupSecret);
            Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);

            using var wrongSecret = await SubmitSetupAsync(first, firstToken, "wrongSecret", "wrong-setup-secret");
            Assert.Equal(HttpStatusCode.OK, wrongSecret.StatusCode);
            var errorPage = await wrongSecret.Content.ReadAsStringAsync();
            Assert.Contains("The setup secret is incorrect.", errorPage);
            Assert.DoesNotContain("wrong-setup-secret", errorPage);

            using var invalidUser = await SubmitSetupAsync(first, firstToken, "invalid!", SetupSecret);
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
                SubmitSetupAsync(first, firstToken, "adminOne", SetupSecret),
                SubmitSetupAsync(second, secondToken, "adminTwo", SetupSecret));

            foreach (var response in setupAttempts)
            {
                using (response)
                {
                    Assert.Equal("/Account/Login", GetLocalRedirect(response));
                }
            }

            using var throttled = await SubmitSetupAsync(first, firstToken, "extraAttempt", SetupSecret);
            Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        }

        using var restarted = new AccountApp(_storage.FullName, SetupSecret);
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
        using var app = new AccountApp(_storage.FullName, SetupSecret);
        using var admin = CreateClient(app);
        using var anonymous = CreateClient(app);
        using var member = CreateClient(app);

        var setupToken = await ReadFormTokenAsync(admin, "/Setup");
        using var setup = await SubmitSetupAsync(admin, setupToken, "localAdmin", SetupSecret);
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
        Assert.Contains("You’re signed in as an administrator.", await admin.GetStringAsync("/Admin"));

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
        HttpClient client, string? token, string userName, string secret)
    {
        var fields = new Dictionary<string, string>
        {
            ["Input.UserName"] = userName,
            ["Input.Password"] = Password,
            ["Input.ConfirmPassword"] = Password,
            ["Input.Secret"] = secret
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

    private sealed class AccountApp(string dataDirectory, string setupSecret) : WebApplicationFactory<CompanionDbContext>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Storage:DataDirectory"] = dataDirectory,
                    ["Setup:Secret"] = setupSecret
                }));
            return base.CreateHost(builder);
        }
    }
}
