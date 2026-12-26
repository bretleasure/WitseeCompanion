using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using WitseeCompanion.Web.Data;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    private const string ProviderPage = "/Admin/OpenIdConnect";
    private const string LinkPage = "/Admin/LinkOpenIdConnect";
    private const string LocalLoginPage = "/Account/Login";
    private const string PublicBaseUrl = "https://companion.example.test:8443";
    private const string Callback = PublicBaseUrl + "/signin-oidc";
    private const string TestProviderName = "Test organization";
    private const string TestIssuer = "https://identity.example.test/standard";
    private const string TestClientId = "fixture-companion-client";
    private const string TestSecret = "fixture-only-client-secret";
    private const string TestSubject = "fixture-subject";

    [Fact]
    public async Task OidcUsesTheSameStandardAccountAndRevokesItsSessionWhenDisabled()
    {
        using var provider = new TestOidcProvider();
        using (var initial = CreateOidcApp(provider))
        using (var admin = CreateClient(initial))
        {
            await CreateAndSignInAdminAsync(admin);
            var defaults = await admin.GetStringAsync(ProviderPage);
            Assert.Contains("name=\"Input.PublicBaseUrl\" value=\"https://localhost\"", defaults);
            Assert.Contains("id=\"oidc-callback\" value=\"https://localhost/signin-oidc\" readonly", defaults);
            Assert.Contains("Register this exact URL as the redirect URI", defaults);

            var previewPath = ProviderPage + "?handler=CallbackPreview";
            var previewUrl = QueryHelpers.AddQueryString(previewPath, "publicBaseUrl", PublicBaseUrl + "/");
            using var preview = JsonDocument.Parse(await admin.GetStringAsync(previewUrl));
            Assert.Equal(Callback, preview.RootElement.GetProperty("callbackUrl").GetString());

            using var insecure = await SaveOidcAsync(admin, enabled: true, TestSecret, "http://localhost:5152");
            Assert.Equal(HttpStatusCode.OK, insecure.StatusCode);
            var validation = await insecure.Content.ReadAsStringAsync();
            Assert.Contains("class=\"field-validation-error\" data-valmsg-for=\"Input.PublicBaseUrl\"", validation);
            Assert.Contains("OpenID Connect needs an HTTPS base URL.", validation);
            Assert.Contains("id=\"oidc-callback\" value=\"\" readonly", validation);

            using var saved = await SaveOidcAsync(admin, enabled: true, TestSecret);
            Assert.Equal(ProviderPage, GetLocalRedirect(saved));

            var settings = await admin.GetStringAsync(ProviderPage);
            Assert.Contains(Callback, settings);
            Assert.Contains("sign-in is active.", settings);
            Assert.DoesNotContain(TestSecret, settings);
            using var challenge = await TestConnectionAsync(admin);
            using var callback = await admin.GetAsync(PrepareOidcCallback(challenge, provider));
            Assert.Equal(ProviderPage, GetLocalRedirect(callback));
            Assert.Contains("Connection successful.", await admin.GetStringAsync(ProviderPage));

            await using var scope = initial.Services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            Assert.False(await database.UserLogins.AnyAsync());
            Assert.Equal(1, await database.Users.CountAsync());
            var secret = (await database.OidcSettings.SingleAsync()).ProtectedSecret;
            Assert.NotNull(secret);
            Assert.NotEqual(TestSecret, secret);
        }

        using var restarted = CreateOidcApp(provider);
        using var administrator = CreateClient(restarted);
        using var member = CreateClient(restarted);
        using var returning = CreateClient(restarted);
        using var local = await SignInAsync(administrator, "localAdmin", "/Admin");
        Assert.Equal("/Admin", GetLocalRedirect(local));
        var activeSettings = await administrator.GetStringAsync(ProviderPage);
        Assert.Contains("name=\"Input.PublicBaseUrl\" value=\"" + PublicBaseUrl + "\"", activeSettings);
        Assert.Contains("sign-in is active.", activeSettings);

        Assert.Contains("Sign in with " + TestProviderName, await member.GetStringAsync(LocalLoginPage));
        await Task.WhenAll(CompleteOidcAsync(member, provider), CompleteOidcAsync(returning, provider));
        using var home = await member.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        using var blocked = await member.GetAsync(ProviderPage);
        Assert.StartsWith("/Account/AccessDenied", GetLocalRedirect(blocked));
        var memberToken = await ReadFormTokenAsync(member, SettingsPath);
        using var forgedSettings = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = memberToken,
            ["Input.Enabled"] = "false"
        });
        using var forbiddenPost = await member.PostAsync(ProviderPage, forgedSettings);
        Assert.StartsWith("/Account/AccessDenied", GetLocalRedirect(forbiddenPost));

        var claimedCallback = await StartLinkAsync(administrator, provider);
        using var claimed = await administrator.GetAsync(claimedCallback);
        Assert.Equal(LinkPage, GetLocalRedirect(claimed));
        var claimedConfirmation = await administrator.GetStringAsync(LinkPage);
        using var rejectedLink = await ConfirmLinkAsync(administrator, claimedConfirmation);
        Assert.Equal(LinkPage, GetLocalRedirect(rejectedLink));
        Assert.Contains("The link could not be saved.", await administrator.GetStringAsync(LinkPage));

        await using (var scope = restarted.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            var login = await database.UserLogins.SingleAsync();
            Assert.Equal("oidc:" + TestIssuer, login.LoginProvider);
            Assert.Equal(TestSubject, login.ProviderKey);
            var user = await database.Users.SingleAsync(item => item.Id == login.UserId);
            Assert.NotEqual("localAdmin", user.UserName);
            Assert.Null(user.PasswordHash);
            Assert.False(await database.UserRoles.AnyAsync(item => item.UserId == user.Id));
            Assert.Equal(2, await database.Users.CountAsync());
        }

        var token = await ReadFormTokenAsync(administrator, ProviderPage);
        using var disabled = await administrator.PostAsync(ProviderPage, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Input.Enabled"] = "false"
        }));
        Assert.Equal(ProviderPage, GetLocalRedirect(disabled));
        using var revoked = await member.GetAsync("/");
        Assert.StartsWith(LocalLoginPage, GetLocalRedirect(revoked));
        Assert.DoesNotContain("Sign in with " + TestProviderName, await member.GetStringAsync(LocalLoginPage));
        Assert.Contains("Administration", await administrator.GetStringAsync("/Admin"));

        using var reenabled = await SaveOidcAsync(administrator, enabled: true);
        Assert.Equal(ProviderPage, GetLocalRedirect(reenabled));
        await CompleteOidcAsync(member, provider);
    }

    [Fact]
    public async Task LocalAdministratorCanSignInWhenOidcDiscoveryFails()
    {
        using var provider = new TestOidcProvider { DiscoveryUnavailable = true };
        using (var initial = CreateOidcApp(provider, PublicBaseUrl))
        using (var admin = CreateClient(initial))
        {
            await CreateAndSignInAdminAsync(admin);
            Assert.Contains(Callback, await admin.GetStringAsync(ProviderPage));
            using var saved = await SaveOidcAsync(admin, enabled: true, TestSecret, publicBaseUrl: "");
            Assert.Equal(ProviderPage, GetLocalRedirect(saved));
            using var test = await TestConnectionAsync(admin);
            Assert.Contains("Connection test failed.", await admin.GetStringAsync(GetLocalRedirect(test)));
        }

        using var restarted = CreateOidcApp(provider, PublicBaseUrl);
        using var guest = CreateClient(restarted);
        using var challenge = await StartOidcAsync(guest);
        var failurePage = GetLocalRedirect(challenge);
        Assert.StartsWith(LocalLoginPage + "?oidcError=", failurePage);
        Assert.Contains("OpenID Connect sign-in could not be completed.", await guest.GetStringAsync(failurePage));
        using var local = await SignInAsync(guest, "localAdmin", "/Admin");
        Assert.Equal("/Admin", GetLocalRedirect(local));
    }

    [Fact]
    public async Task LinkedAdministratorCanDisablePasswordSignInAndRecoverFromHost()
    {
        using var provider = new TestOidcProvider();
        string administratorId;
        using (var initial = CreateOidcApp(provider))
        using (var admin = CreateClient(initial))
        {
            await CreateAndSignInAdminAsync(admin);
            using var saved = await SaveOidcAsync(admin, enabled: true, TestSecret);
            Assert.Equal(ProviderPage, GetLocalRedirect(saved));

            await using var scope = initial.Services.CreateAsyncScope();
            administratorId = await scope.ServiceProvider.GetRequiredService<CompanionDbContext>()
                .Users.Select(user => user.Id).SingleAsync();
        }

        using (var restarted = CreateOidcApp(provider))
        using (var admin = CreateClient(restarted))
        using (var oidcAdmin = CreateClient(restarted))
        using (var guest = CreateClient(restarted))
        {
            using var signedIn = await SignInAsync(admin, "localAdmin", "/Admin");
            Assert.Equal("/Admin", GetLocalRedirect(signedIn));
            using var premature = await SaveOidcAsync(admin, enabled: true, disablePasswordLogin: true);
            Assert.Equal(HttpStatusCode.OK, premature.StatusCode);
            Assert.Contains("before turning off password sign-in", await premature.Content.ReadAsStringAsync());

            var staleCallback = await StartLinkAsync(admin, provider);
            var token = await ReadFormTokenAsync(admin, "/Admin");
            using var logoutForm = new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
            using var logout = await admin.PostAsync("/Account/Logout", logoutForm);
            Assert.Equal(LocalLoginPage, GetLocalRedirect(logout));
            using var newSession = await SignInAsync(admin, "localAdmin", "/Admin");
            Assert.Equal("/Admin", GetLocalRedirect(newSession));

            using var stale = await admin.GetAsync(staleCallback);
            Assert.Equal(LinkPage + "?failed=true", GetLocalRedirect(stale));

            var callback = await StartLinkAsync(admin, provider);
            using var pending = await admin.GetAsync(callback);
            Assert.Equal(LinkPage, GetLocalRedirect(pending));
            var confirmation = await admin.GetStringAsync(LinkPage);
            Assert.Contains(TestSubject, confirmation);
            await using var scope = restarted.Services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            Assert.False(await database.UserLogins.AnyAsync());
            using var linked = await ConfirmLinkAsync(admin, confirmation);
            Assert.Equal(LinkPage, GetLocalRedirect(linked));
            Assert.Contains("Account linked.", await admin.GetStringAsync(LinkPage));
            Assert.Equal(administratorId, (await database.UserLogins.SingleAsync()).UserId);

            await CompleteOidcAsync(oidcAdmin, provider);
            Assert.Contains("Administration", await oidcAdmin.GetStringAsync("/Admin"));
            using var disabled = await SaveOidcAsync(oidcAdmin, enabled: true, disablePasswordLogin: true);
            Assert.Equal(ProviderPage, GetLocalRedirect(disabled));
            Assert.Contains("sign-in is active.", await oidcAdmin.GetStringAsync(ProviderPage));

            var otherAdminId = await CreateManagedMemberAsync(restarted);
            var roleToken = await ReadFormTokenAsync(oidcAdmin, AdminUsersPath);
            using var promoted = await PostUserRoleAsync(oidcAdmin, otherAdminId, true, roleToken);
            Assert.Equal(AdminUsersPath, GetLocalRedirect(promoted));
            using var protectedRole = await PostUserRoleAsync(oidcAdmin, administratorId, false, roleToken);
            Assert.Contains("Keep an administrator linked to the active provider",
                await protectedRole.Content.ReadAsStringAsync());

            var login = await guest.GetStringAsync(LocalLoginPage);
            Assert.Contains("Sign in with " + TestProviderName, login);
            Assert.DoesNotContain("autocomplete=\"current-password\"", login);
            using var blockedPassword = await SignInAsync(guest, "localAdmin", "/Admin");
            Assert.Equal(HttpStatusCode.Forbidden, blockedPassword.StatusCode);
            await CompleteOidcAsync(guest, provider);
            using var adminPage = await guest.GetAsync("/Admin");
            Assert.Equal(HttpStatusCode.OK, adminPage.StatusCode);

            using var locked = await SaveOidcAsync(oidcAdmin, enabled: false, disablePasswordLogin: true);
            Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
            Assert.Contains("Activate OpenID Connect", await locked.Content.ReadAsStringAsync());
        }

        using var recovery = CreateOidcApp(provider, allowPasswordRecovery: true);
        using var recoveredAdmin = CreateClient(recovery);
        using var recovered = await SignInAsync(recoveredAdmin, "localAdmin", "/Admin");
        Assert.Equal("/Admin", GetLocalRedirect(recovered));
        Assert.Contains("recovery setting.", await recoveredAdmin.GetStringAsync(ProviderPage));
        using var turnOff = await SaveOidcAsync(recoveredAdmin, enabled: false);
        Assert.Equal(ProviderPage, GetLocalRedirect(turnOff));
        await using var recoveryScope = recovery.Services.CreateAsyncScope();
        var settings = await recoveryScope.ServiceProvider.GetRequiredService<CompanionDbContext>().OidcSettings.SingleAsync();
        Assert.False(settings.DisablePasswordLogin);
    }

    [Fact]
    public async Task RejectedPushedAuthorizationShowsAnErrorOnLinkAndSignIn()
    {
        using var provider = new TestOidcProvider { RejectPushedAuthorization = true };
        using (var initial = CreateOidcApp(provider))
        using (var admin = CreateClient(initial))
        {
            await CreateAndSignInAdminAsync(admin);
            using var saved = await SaveOidcAsync(admin, enabled: true, TestSecret);
            Assert.Equal(ProviderPage, GetLocalRedirect(saved));
        }

        using var active = CreateOidcApp(provider);
        using var administrator = CreateClient(active);
        using var local = await SignInAsync(administrator, "localAdmin", "/Admin");
        Assert.Equal("/Admin", GetLocalRedirect(local));

        using var link = await SubmitLinkStartAsync(administrator);
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);
        var error = await link.Content.ReadAsStringAsync();
        Assert.Contains("Check that the callback URL shown in OpenID Connect settings is registered for this client.", error);
        Assert.DoesNotContain("fixture-provider-error", error);

        using var visitor = CreateClient(active);
        using var signIn = await StartOidcAsync(visitor);
        Assert.Equal("/Account/Login?oidcError=True", GetLocalRedirect(signIn), ignoreCase: true);
    }

    private static async Task<HttpResponseMessage> ConfirmLinkAsync(HttpClient client, string confirmationPage)
    {
        var confirmationId = Regex.Match(confirmationPage, "name=\"confirmationId\" value=\"([^\"]+)\"");
        Assert.True(confirmationId.Success);
        var token = await ReadFormTokenAsync(client, LinkPage);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["confirmationId"] = confirmationId.Groups[1].Value
        });
        return await client.PostAsync(LinkPage + "?handler=Confirm", form);
    }

    private static async Task<HttpResponseMessage> SubmitLinkStartAsync(HttpClient client)
    {
        var token = await ReadFormTokenAsync(client, LinkPage);
        using var fields = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["password"] = Password
        });
        return await client.PostAsync(LinkPage + "?handler=Start", fields);
    }

    private static async Task<string> StartLinkAsync(HttpClient client, TestOidcProvider provider)
    {
        using var challenge = await SubmitLinkStartAsync(client);
        var callback = PrepareOidcCallback(challenge, provider);
        Assert.Equal("query", QueryHelpers.ParseQuery(challenge.Headers.Location!.Query)["response_mode"].ToString());
        return callback;
    }

    private AccountApp CreateOidcApp(
        TestOidcProvider provider, string? configuredBaseUrl = null, bool allowPasswordRecovery = false) =>
        new(_storage.FullName, configure: builder =>
    {
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Oidc:PublicBaseUrl"] = configuredBaseUrl,
                ["Oidc:AllowPasswordRecovery"] = allowPasswordRecovery.ToString()
            }));
        builder.ConfigureServices(services => services.AddSingleton<IHttpMessageHandlerBuilderFilter>(new OidcTestFilter(provider)));
    });

    private static async Task<HttpResponseMessage> SaveOidcAsync(
        HttpClient client, bool enabled, string? secret = null, string publicBaseUrl = PublicBaseUrl,
        bool disablePasswordLogin = false)
    {
        var token = await ReadFormTokenAsync(client, ProviderPage);
        using var fields = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Input.Enabled"] = enabled ? "true" : "false",
            ["Input.DisablePasswordLogin"] = disablePasswordLogin ? "true" : "false",
            ["Input.ProviderName"] = TestProviderName,
            ["Input.Issuer"] = TestIssuer,
            ["Input.ClientId"] = TestClientId,
            ["Input.PublicBaseUrl"] = publicBaseUrl,
            ["Input.ClientSecret"] = secret ?? ""
        });
        return await client.PostAsync(ProviderPage, fields);
    }

    private static async Task<HttpResponseMessage> TestConnectionAsync(HttpClient client)
    {
        var token = await ReadFormTokenAsync(client, ProviderPage);
        using var fields = new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
        return await client.PostAsync(ProviderPage + "?handler=Test", fields);
    }

    private static async Task<HttpResponseMessage> StartOidcAsync(HttpClient client)
    {
        var token = await ReadFormTokenAsync(client, LocalLoginPage);
        using var fields = new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
        return await client.PostAsync(LocalLoginPage + "?handler=Oidc", fields);
    }

    private static async Task CompleteOidcAsync(HttpClient client, TestOidcProvider provider)
    {
        using var challenge = await StartOidcAsync(client);
        using var signedIn = await client.GetAsync(PrepareOidcCallback(challenge, provider));
        Assert.Equal("/", GetLocalRedirect(signedIn));
    }

    private static string PrepareOidcCallback(HttpResponseMessage challenge, TestOidcProvider provider)
    {
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        var authorizationUrl = Assert.IsType<Uri>(challenge.Headers.Location);
        Assert.Equal(TestIssuer + "/authorize", authorizationUrl.GetLeftPart(UriPartial.Path));
        var query = QueryHelpers.ParseQuery(authorizationUrl.Query);
        Assert.Equal("code", query["response_type"].ToString());
        Assert.Equal(Callback, query["redirect_uri"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        var code = provider.Authorize(query["nonce"].ToString(), query["code_challenge"].ToString());

        return QueryHelpers.AddQueryString("/signin-oidc", new Dictionary<string, string?>
        {
            ["code"] = code,
            ["state"] = query["state"].ToString()
        });
    }

    private sealed class OidcTestFilter(TestOidcProvider provider) : IHttpMessageHandlerBuilderFilter
    {
        public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next) => builder =>
        {
            next(builder);
            if (builder.Name == "OidcBackchannel")
            {
                builder.PrimaryHandler = new OidcTestTransport(provider);
            }
        };
    }

    private sealed class OidcTestTransport(TestOidcProvider provider) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            provider.ReplyAsync(request, cancellationToken);
    }

    private sealed class TestOidcProvider : IDisposable
    {
        private readonly RSA _rsa = RSA.Create(2048);
        private readonly ConcurrentDictionary<string, (string Nonce, string Challenge)> _codes = new();

        public bool DiscoveryUnavailable { get; init; }
        public bool RejectPushedAuthorization { get; init; }

        public string Authorize(string nonce, string challenge)
        {
            Assert.NotEmpty(nonce);
            Assert.NotEmpty(challenge);
            var code = Guid.NewGuid().ToString("N");
            Assert.True(_codes.TryAdd(code, (nonce, challenge)));
            return code;
        }

        public async Task<HttpResponseMessage> ReplyAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            switch (request.RequestUri!.AbsoluteUri)
            {
                case TestIssuer + "/.well-known/openid-configuration":
                    return DiscoveryUnavailable ? WitseeReply(HttpStatusCode.ServiceUnavailable) : Json(new
                    {
                        issuer = TestIssuer,
                        authorization_endpoint = TestIssuer + "/authorize",
                        pushed_authorization_request_endpoint = RejectPushedAuthorization ? TestIssuer + "/par" : null,
                        token_endpoint = TestIssuer + "/token",
                        jwks_uri = TestIssuer + "/keys",
                        response_types_supported = new[] { "code" },
                        subject_types_supported = new[] { "public" },
                        id_token_signing_alg_values_supported = new[] { "RS256" }
                    });

                case TestIssuer + "/par":
                    Assert.True(RejectPushedAuthorization);
                    Assert.Equal(HttpMethod.Post, request.Method);
                    var pushedRequest = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
                    Assert.Equal(Callback, pushedRequest["redirect_uri"].ToString());
                    return WitseeReply(HttpStatusCode.BadRequest, """{"error":"invalid_request","error_description":"fixture-provider-error"}""");

                case TestIssuer + "/keys":
                    var key = _rsa.ExportParameters(false);
                    return Json(new { keys = new[] { new
                    {
                        kty = "RSA", kid = "fixture-key", use = "sig", alg = "RS256",
                        n = Base64UrlEncoder.Encode(key.Modulus!), e = Base64UrlEncoder.Encode(key.Exponent!)
                    } } });

                case TestIssuer + "/token":
                    Assert.Equal(HttpMethod.Post, request.Method);
                    var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
                    Assert.Equal("authorization_code", form["grant_type"].ToString());
                    Assert.Equal(TestClientId, form["client_id"].ToString());
                    Assert.Equal(TestSecret, form["client_secret"].ToString());
                    Assert.Equal(Callback, form["redirect_uri"].ToString());
                    Assert.True(_codes.TryRemove(form["code"].ToString(), out var authorization));
                    Assert.Equal(authorization.Challenge,
                        Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString()))));
                    string token;
                    lock (_rsa)
                    {
                        token = IssueIdToken(authorization.Nonce);
                    }
                    return Json(new { access_token = "fixture-access-token", token_type = "Bearer", expires_in = 300, id_token = token });

                default:
                    throw new InvalidOperationException("Unexpected fixture OIDC endpoint.");
            }
        }

        private string IssueIdToken(string nonce)
        {
            var now = DateTime.UtcNow;
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = TestIssuer,
                Audience = TestClientId,
                IssuedAt = now,
                NotBefore = now,
                Expires = now.AddMinutes(5),
                Claims = new Dictionary<string, object>
                {
                    ["sub"] = TestSubject,
                    ["nonce"] = nonce,
                    ["preferred_username"] = "localAdmin",
                    ["role"] = "Administrator"
                },
                SigningCredentials = new SigningCredentials(new RsaSecurityKey(_rsa) { KeyId = "fixture-key" },
                    SecurityAlgorithms.RsaSha256)
            });
        }

        private static HttpResponseMessage Json(object value) => WitseeReply(HttpStatusCode.OK, JsonSerializer.Serialize(value));

        public void Dispose() => _rsa.Dispose();
    }
}
