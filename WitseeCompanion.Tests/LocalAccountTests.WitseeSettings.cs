using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using WitseeCompanion.Web.Data;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    private const string SettingsPath = "/Settings";
    private const string AdminWitseeToken = "fake-witsee-token-for-admin";
    private const string MemberWitseeToken = "fake-witsee-token-for-member";

    [Fact]
    public async Task WitseeTokenSurvivesRestartAndFailedReplacements()
    {
        const string rejectedToken = "fake-rejected-witsee-token";
        const string unavailableToken = "fake-witsee-token-during-outage";
        const string malformedToken = "fake-witsee-token-with-null-response";
        const string missingItemsToken = "fake-witsee-token-without-items";
        const string nullEntryToken = "fake-witsee-token-with-null-entry";
        var requests = new ConcurrentQueue<string>();

        Task<HttpResponseMessage> Reply(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var token = ReadWitseeToken(request);
            requests.Enqueue(token);
            return Task.FromResult(token switch
            {
                AdminWitseeToken => WitseeReply(HttpStatusCode.OK),
                rejectedToken => WitseeReply(HttpStatusCode.Unauthorized, rejectedToken),
                unavailableToken => WitseeReply(HttpStatusCode.ServiceUnavailable, unavailableToken),
                malformedToken => WitseeReply(HttpStatusCode.OK, "null"),
                missingItemsToken => WitseeReply(HttpStatusCode.OK, "{}"),
                nullEntryToken => WitseeReply(HttpStatusCode.OK, """{"items":[null]}"""),
                _ => throw new InvalidOperationException("Unexpected token sent to the test transport.")
            });
        }

        string protectedToken;
        using (var app = new AccountApp(_storage.FullName, Reply))
        using (var admin = CreateClient(app))
        using (var anonymous = CreateClient(app))
        {
            await CreateAndSignInAdminAsync(admin);
            using var challenge = await anonymous.GetAsync(SettingsPath);
            Assert.StartsWith("/Account/Login", GetLocalRedirect(challenge));

            using var missingAntiforgery = await admin.PostAsync(
                $"{SettingsPath}?handler=Save", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["token"] = AdminWitseeToken
                }));
            Assert.Equal(HttpStatusCode.BadRequest, missingAntiforgery.StatusCode);
            Assert.Empty(requests);

            using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
            Assert.Equal(SettingsPath, GetLocalRedirect(saved));
            Assert.All(saved.Headers.GetValues("Set-Cookie"), cookie => Assert.DoesNotContain(AdminWitseeToken, cookie));
            var settings = await admin.GetStringAsync(SettingsPath);
            Assert.Contains("A token is saved for your account.", settings);
            Assert.Contains("placeholder=\"••••••••\"", WebUtility.HtmlDecode(settings));
            Assert.Contains("Is this token for the same Witsee account?", settings);
            Assert.DoesNotContain(AdminWitseeToken, settings);

            await using var scope = app.Services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            var credential = await database.WitseeCredentials.AsNoTracking().SingleAsync();
            Assert.Equal((await database.Users.SingleAsync()).Id, credential.UserId);
            Assert.False(string.IsNullOrWhiteSpace(credential.ProtectedToken));
            Assert.DoesNotContain(AdminWitseeToken, credential.ProtectedToken);
            Assert.NotEqual(default, credential.UpdatedAtUtc);
            protectedToken = credential.ProtectedToken;

            using var rejected = await PostWitseeSettingsAsync(admin, "Save", rejectedToken);
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            var rejectedPage = await rejected.Content.ReadAsStringAsync();
            Assert.Contains("Witsee rejected the token.", rejectedPage);
            Assert.DoesNotContain(rejectedToken, rejectedPage);

            using var unavailable = await PostWitseeSettingsAsync(admin, "Save", unavailableToken);
            Assert.Equal(HttpStatusCode.OK, unavailable.StatusCode);
            var unavailablePage = await unavailable.Content.ReadAsStringAsync();
            Assert.Contains("Witsee could not verify the token right now.", unavailablePage);
            Assert.DoesNotContain(unavailableToken, unavailablePage);

            foreach (var candidate in new[] { malformedToken, missingItemsToken, nullEntryToken })
            {
                using var malformed = await PostWitseeSettingsAsync(admin, "Save", candidate);
                Assert.Equal(HttpStatusCode.OK, malformed.StatusCode);
                Assert.Contains("Witsee could not verify the token right now.", await malformed.Content.ReadAsStringAsync());
            }
            Assert.Equal(protectedToken, (await database.WitseeCredentials.AsNoTracking().SingleAsync()).ProtectedToken);
        }

        using var restarted = new AccountApp(_storage.FullName, Reply);
        using var returningAdmin = CreateClient(restarted);
        using var login = await SignInAsync(returningAdmin, "localAdmin", SettingsPath);
        Assert.Equal(SettingsPath, GetLocalRedirect(login));
        using var verified = await PostWitseeSettingsAsync(returningAdmin, "Verify");
        Assert.Equal(SettingsPath, GetLocalRedirect(verified));
        Assert.Contains("The saved token connected to Witsee.", await returningAdmin.GetStringAsync(SettingsPath));
        Assert.Equal(AdminWitseeToken, requests.Last());
    }

    [Fact]
    public async Task SettingsUseTheSignedInOwnerAndAnUnreadableTokenCanBeReplaced()
    {
        const string replacement = "fake-witsee-token-after-recovery";
        var requests = new ConcurrentQueue<string>();

        using var app = new AccountApp(_storage.FullName, (request, _) =>
        {
            requests.Enqueue(ReadWitseeToken(request));
            return Task.FromResult(WitseeReply(HttpStatusCode.OK));
        });
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);

        string adminId;
        string memberId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            adminId = (await users.FindByNameAsync("localAdmin"))!.Id;
            var regularUser = new IdentityUser("member");
            Assert.True((await users.CreateAsync(regularUser, Password)).Succeeded);
            memberId = regularUser.Id;
        }

        using var memberLogin = await SignInAsync(member, "member", SettingsPath);
        Assert.Equal(SettingsPath, GetLocalRedirect(memberLogin));
        using var savedAdmin = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken, claimedUserId: memberId);
        Assert.Equal(SettingsPath, GetLocalRedirect(savedAdmin));
        using var savedMember = await PostWitseeSettingsAsync(member, "Save", MemberWitseeToken, claimedUserId: adminId);
        Assert.Equal(SettingsPath, GetLocalRedirect(savedMember));

        using var verifiedAdmin = await PostWitseeSettingsAsync(admin, "Verify", claimedUserId: memberId);
        Assert.Equal(SettingsPath, GetLocalRedirect(verifiedAdmin));
        Assert.Equal(AdminWitseeToken, requests.Last());
        using var verifiedMember = await PostWitseeSettingsAsync(member, "Verify", claimedUserId: adminId);
        Assert.Equal(SettingsPath, GetLocalRedirect(verifiedMember));
        Assert.Equal(MemberWitseeToken, requests.Last());

        await using var databaseScope = app.Services.CreateAsyncScope();
        var database = databaseScope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var adminCredential = await database.WitseeCredentials.SingleAsync(credential => credential.UserId == adminId);
        var memberCredential = await database.WitseeCredentials.SingleAsync(credential => credential.UserId == memberId);
        adminCredential.ProtectedToken = memberCredential.ProtectedToken;
        await database.SaveChangesAsync();

        var requestCount = requests.Count;
        using var unreadable = await PostWitseeSettingsAsync(admin, "Verify");
        Assert.Equal(HttpStatusCode.OK, unreadable.StatusCode);
        Assert.Contains("The saved token could not be read.", await unreadable.Content.ReadAsStringAsync());
        Assert.Equal(requestCount, requests.Count);

        using var recovered = await PostWitseeSettingsAsync(admin, "Save", replacement);
        Assert.Equal(SettingsPath, GetLocalRedirect(recovered));
        using var verifiedReplacement = await PostWitseeSettingsAsync(admin, "Verify");
        Assert.Equal(SettingsPath, GetLocalRedirect(verifiedReplacement));
        Assert.Equal(replacement, requests.Last());

        using var removed = await PostWitseeSettingsAsync(admin, "Remove", claimedUserId: memberId);
        Assert.Equal(SettingsPath, GetLocalRedirect(removed));
        Assert.Equal(memberId, (await database.WitseeCredentials.AsNoTracking().SingleAsync()).UserId);
    }

    [Fact]
    public async Task AReplacementWaitingOnWitseeCannotRestoreARemovedToken()
    {
        const string pendingToken = "fake-pending-witsee-token";
        var validationStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowValidation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait = TimeSpan.FromSeconds(10);

        using var app = new AccountApp(_storage.FullName, async (request, cancellationToken) =>
        {
            if (ReadWitseeToken(request) == pendingToken)
            {
                validationStarted.TrySetResult();
                await allowValidation.Task.WaitAsync(wait, cancellationToken);
            }

            return WitseeReply(HttpStatusCode.OK);
        });
        using var admin = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
        Assert.Equal(SettingsPath, GetLocalRedirect(saved));

        var replacement = PostWitseeSettingsAsync(admin, "Save", pendingToken);
        try
        {
            await validationStarted.Task.WaitAsync(wait);
            using var removed = await PostWitseeSettingsAsync(admin, "Remove");
            Assert.Equal(SettingsPath, GetLocalRedirect(removed));
        }
        finally
        {
            allowValidation.TrySetResult();
        }

        using var conflicted = await replacement.WaitAsync(wait);
        Assert.Equal(HttpStatusCode.OK, conflicted.StatusCode);
        Assert.Contains("The saved token changed while this request was running.", await conflicted.Content.ReadAsStringAsync());

        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        Assert.False(await database.WitseeCredentials.AnyAsync());
    }

    private static async Task CreateAndSignInAdminAsync(HttpClient client)
    {
        var antiForgeryToken = await ReadFormTokenAsync(client, "/Setup");
        using var setup = await SubmitSetupAsync(client, antiForgeryToken, "localAdmin");
        Assert.Equal("/Account/Login", GetLocalRedirect(setup));
        using var login = await SignInAsync(client, "localAdmin", SettingsPath);
        Assert.Equal(SettingsPath, GetLocalRedirect(login));
    }

    private static async Task<HttpResponseMessage> PostWitseeSettingsAsync(
        HttpClient client, string handler, string? token = null, string? claimedUserId = null, bool startNewArchive = false)
    {
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await ReadFormTokenAsync(client, SettingsPath)
        };
        if (token is not null)
        {
            fields["token"] = token;
        }

        if (claimedUserId is not null)
        {
            fields["userId"] = claimedUserId;
        }

        if (startNewArchive)
        {
            fields["startNewArchive"] = "true";
        }

        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync($"{SettingsPath}?handler={handler}", content);
    }

    private static string ReadWitseeToken(HttpRequestMessage request)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/api/integrations/v1/bowling-sessions", request.RequestUri?.AbsolutePath);
        Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
        return request.Headers.Authorization!.Parameter!;
    }

    private static HttpResponseMessage WitseeReply(HttpStatusCode status, string body = """{"items":[]}""")
    {
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }

    private sealed class WitseeTransportOverride(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : IHttpMessageHandlerBuilderFilter
    {
        public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next)
        {
            return builder =>
            {
                next(builder);
                builder.PrimaryHandler = new CredentialTestTransport(send);
            };
        }
    }

    private sealed class CredentialTestTransport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await send(request, cancellationToken);
            response.RequestMessage = request;
            return response;
        }
    }
}
