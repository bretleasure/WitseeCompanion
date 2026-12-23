using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WitseeCompanion.Web.Data;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    [Fact]
    public async Task DeletingArchiveItemsWorksOfflineAndKeepsThemOutOfLaterSyncs()
    {
        var requests = new ConcurrentQueue<string>();
        var offline = false;
        Task<HttpResponseMessage> Reply(HttpRequestMessage request, CancellationToken _)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            requests.Enqueue(request.RequestUri!.AbsolutePath);
            return Task.FromResult(offline ? WitseeReply(HttpStatusCode.ServiceUnavailable) : DeletionFixture(request));
        }

        string sourceId;
        using (var app = new AccountApp(_storage.FullName, Reply))
        using (var admin = CreateClient(app))
        using (var member = CreateClient(app))
        {
            await CreateAndSignInAdminAsync(admin);
            using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
            Assert.Equal(SettingsPath, GetLocalRedirect(saved));
            await ImportArchiveAsync(admin);

            await using var scope = app.Services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var ownerId = (await users.FindByNameAsync("localAdmin"))!.Id;
            sourceId = await database.ArchiveSources.Where(item => item.UserId == ownerId).Select(item => item.Id).SingleAsync();
            Assert.Equal(3, await database.ArchivedThrows.CountAsync(item => item.UserId == ownerId && item.VisualizationJson != null));

            Assert.True((await users.CreateAsync(new IdentityUser("member"), Password)).Succeeded);
            using var memberLogin = await SignInAsync(member, "member", "/");
            Assert.Equal("/", GetLocalRedirect(memberLogin));
            using var memberToken = await PostWitseeSettingsAsync(member, "Save", MemberWitseeToken);
            Assert.Equal(SettingsPath, GetLocalRedirect(memberToken));
            await ImportArchiveAsync(member);
            Assert.Contains("<strong>350</strong>", BaselineRpmPanel(await admin.GetStringAsync(BaselinePath)));

            offline = true;
            requests.Clear();
            var throwPath = $"/Sessions/501/Delete/51?sourceId={sourceId}";
            Assert.Contains(throwPath, await admin.GetStringAsync($"/Sessions/501/Throws/51?sourceId={sourceId}"));
            var confirmation = await admin.GetStringAsync(throwPath);
            Assert.Contains("Throw #1", confirmation);
            Assert.Contains("League", confirmation);
            Assert.Contains("The original in Witsee is unaffected.", confirmation);

            using var unconfirmed = await admin.PostAsync(throwPath, new FormUrlEncodedContent([]));
            Assert.Equal(HttpStatusCode.BadRequest, unconfirmed.StatusCode);

            var memberFormToken = await ReadFormTokenAsync(member, SettingsPath);
            using var unauthorized = await PostArchiveDeletionAsync(member, throwPath, memberFormToken);
            Assert.Equal(HttpStatusCode.NotFound, unauthorized.StatusCode);

            var formToken = await ReadFormTokenAsync(admin, throwPath);
            using var wrongSession = await PostArchiveDeletionAsync(admin, $"/Sessions/501/Delete/61?sourceId={sourceId}", formToken);
            Assert.Equal(HttpStatusCode.NotFound, wrongSession.StatusCode);

            using var deletedThrow = await PostArchiveDeletionAsync(admin, throwPath, formToken);
            Assert.Equal($"/Sessions/501?sourceId={sourceId}", GetLocalRedirect(deletedThrow));
            using var repeatedThrow = await PostArchiveDeletionAsync(admin, throwPath, formToken);
            Assert.Equal($"/Sessions/501?sourceId={sourceId}", GetLocalRedirect(repeatedThrow));
            var remaining = await admin.GetStringAsync($"/Sessions/501?sourceId={sourceId}");
            Assert.Contains("1 throw", remaining);
            Assert.Matches(@">\s*#2\s*</a>", remaining);
            Assert.DoesNotContain("/Throws/51?", remaining);
            Assert.Contains("<strong>300</strong>", BaselineRpmPanel(remaining));
            Assert.Contains("<strong>400</strong>", BaselineRpmPanel(await admin.GetStringAsync(BaselinePath)));
            using var hiddenThrow = await admin.GetAsync($"/Sessions/501/Throws/51?sourceId={sourceId}");
            Assert.Equal(HttpStatusCode.NotFound, hiddenThrow.StatusCode);

            var sessionPath = $"/Sessions/502/Delete?sourceId={sourceId}";
            Assert.Contains("<strong>Practice</strong>", await admin.GetStringAsync(sessionPath));
            formToken = await ReadFormTokenAsync(admin, sessionPath);
            using var deletedSession = await PostArchiveDeletionAsync(admin, sessionPath, formToken);
            Assert.Equal("/", GetLocalRedirect(deletedSession));
            Assert.DoesNotContain(">Practice</h2>", await admin.GetStringAsync("/"));
            using var hiddenSession = await admin.GetAsync($"/Sessions/502?sourceId={sourceId}");
            Assert.Equal(HttpStatusCode.NotFound, hiddenSession.StatusCode);

            Assert.Equal(new long[] { 52 }, await database.ArchivedThrows.Where(item => item.UserId == ownerId)
                .Select(item => item.ThrowId).ToArrayAsync());
            Assert.Equal(2, await database.ArchivedDeletions.CountAsync(item => item.UserId == ownerId));
            Assert.Contains("<strong>350</strong>", BaselineRpmPanel(await member.GetStringAsync(BaselinePath)));
            Assert.Empty(requests);
        }

        offline = false;
        using var restarted = new AccountApp(_storage.FullName, Reply);
        using var returning = CreateClient(restarted);
        using var login = await SignInAsync(returning, "localAdmin", "/");
        Assert.Equal("/", GetLocalRedirect(login));
        using var refreshed = await PostArchiveImportAsync(returning, recheck: true);
        Assert.Equal(SettingsPath, GetLocalRedirect(refreshed));
        Assert.Contains("Sync complete.", await returning.GetStringAsync(SettingsPath));
        Assert.DoesNotContain(ArchiveSessionsPath + "/502", requests);
        Assert.DoesNotContain(ArchiveThrowsPath + "/51", requests);
        Assert.Contains("<strong>300</strong>", BaselineRpmPanel(await returning.GetStringAsync(BaselinePath)));
        var cards = await returning.GetStringAsync("/");
        Assert.Contains(">League</h2>", cards);
        Assert.DoesNotContain(">Practice</h2>", cards);
        using var missing = await returning.GetAsync($"/Sessions/501/Throws/51?sourceId={sourceId}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task ASessionDeletedWhileWitseeIsReturningItsThrowsIsNotRecreated()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pause = false;
        async Task<HttpResponseMessage> Reply(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (pause && request.RequestUri?.AbsolutePath == ArchiveSessionsPath + "/501/throws")
            {
                started.TrySetResult();
                await finish.Task.WaitAsync(cancellationToken);
            }

            return DeletionFixture(request);
        }

        using var app = new AccountApp(_storage.FullName, Reply);
        using var admin = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
        Assert.Equal(SettingsPath, GetLocalRedirect(saved));
        await ImportArchiveAsync(admin);

        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var sourceId = await database.ArchiveSources.Select(item => item.Id).SingleAsync();
        var deletePath = $"/Sessions/501/Delete?sourceId={sourceId}";
        var deleteToken = await ReadFormTokenAsync(admin, deletePath);
        var syncToken = await ReadFormTokenAsync(admin, SettingsPath);
        pause = true;

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = syncToken,
            ["recheck"] = "true"
        });
        using var queued = await admin.PostAsync(SettingsPath + "?handler=Import", form);
        Assert.Equal(SettingsPath, GetLocalRedirect(queued));
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(15));
            using var deleted = await PostArchiveDeletionAsync(admin, deletePath, deleteToken);
            Assert.Equal("/", GetLocalRedirect(deleted));
        }
        finally
        {
            finish.TrySetResult();
        }

        await WaitForArchiveSyncAsync(admin);
        Assert.Contains("Sync complete.", await admin.GetStringAsync(SettingsPath));
        Assert.False(await database.ArchivedSessions.AnyAsync(item => item.SessionId == 501));
        Assert.False(await database.ArchivedThrows.AnyAsync(item => item.SessionId == 501));
        Assert.Contains("<strong>500</strong>", BaselineRpmPanel(await admin.GetStringAsync(BaselinePath)));
    }

    private static async Task<HttpResponseMessage> PostArchiveDeletionAsync(HttpClient client, string path, string token)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
        return await client.PostAsync(path, form);
    }

    private static HttpResponseMessage DeletionFixture(HttpRequestMessage request)
    {
        const string league = """{"id":501,"name":"League","throwsCount":2}""";
        const string practice = """{"id":502,"name":"Practice","throwsCount":1}""";

        return request.RequestUri!.AbsolutePath switch
        {
            ArchiveSessionsPath => WitseeReply(HttpStatusCode.OK, $$"""{"items":[{{league}},{{practice}}]}"""),
            ArchiveSessionsPath + "/501" => WitseeReply(HttpStatusCode.OK, league),
            ArchiveSessionsPath + "/502" => WitseeReply(HttpStatusCode.OK, practice),
            ArchiveSessionsPath + "/501/throws" => WitseeReply(HttpStatusCode.OK, """
                {"items":[{"id":51,"bowlingSessionId":501,"throwNumber":1,"releaseRpm":100},
                          {"id":52,"bowlingSessionId":501,"throwNumber":2,"releaseRpm":300}]}
                """),
            ArchiveSessionsPath + "/502/throws" => WitseeReply(HttpStatusCode.OK,
                """{"items":[{"id":61,"bowlingSessionId":502,"throwNumber":1,"releaseRpm":500}]}"""),
            ArchiveThrowsPath + "/51" => WitseeReply(HttpStatusCode.OK, """{"id":51,"bowlingSessionId":501}"""),
            ArchiveThrowsPath + "/52" => WitseeReply(HttpStatusCode.OK, """{"id":52,"bowlingSessionId":501}"""),
            ArchiveThrowsPath + "/61" => WitseeReply(HttpStatusCode.OK, """{"id":61,"bowlingSessionId":502}"""),
            ArchiveThrowsPath + "/51/visualisation" => ArchiveVisualization(501, 51),
            ArchiveThrowsPath + "/52/visualisation" => ArchiveVisualization(501, 52),
            ArchiveThrowsPath + "/61/visualisation" => ArchiveVisualization(502, 61),
            _ => throw new InvalidOperationException($"Unexpected archive deletion test path {request.RequestUri.AbsolutePath}.")
        };
    }
}
