using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WitseeCompanion.Web.Archive;
using WitseeCompanion.Web.Data;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    private const string ArchiveSessionsPath = "/api/integrations/v1/bowling-sessions";
    private const string ArchiveThrowsPath = "/api/integrations/v1/throws";

    [Fact]
    public async Task ArchivingFollowsPagesAndKeepsHistoryAcrossUpstreamDeletesAndRestart()
    {
        var requests = new ConcurrentQueue<string>();
        var stage = 0;
        Task<HttpResponseMessage> Reply(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(AdminWitseeToken, request.Headers.Authorization?.Parameter);
            var uri = request.RequestUri!;
            requests.Enqueue(uri.PathAndQuery);
            var query = QueryHelpers.ParseQuery(uri.Query);
            var firstSession = stage < 2
                ? """{"id":101,"name":"League","throwsCount":2,"oilPatternLength":42}"""
                : """{"id":101,"name":"League","throwsCount":1}""";
            var otherSession = stage == 0
                ? """{"id":102,"name":"Practice","throwsCount":1}"""
                : """{"id":103,"name":"New practice","throwsCount":1}""";

            return Task.FromResult(uri.AbsolutePath switch
            {
                ArchiveSessionsPath when query.Count == 0 => WitseeReply(HttpStatusCode.OK,
                    $$"""{"totalCount":2,"nextCursor":"sessions+older","items":[{{firstSession}}]}"""),
                ArchiveSessionsPath when query["cursor"].ToString() == "sessions+older" => WitseeReply(HttpStatusCode.OK,
                    $$"""{"totalCount":2,"items":[{{otherSession}}]}"""),
                ArchiveSessionsPath + "/101" => WitseeReply(HttpStatusCode.OK, firstSession),
                ArchiveSessionsPath + "/102" when stage == 0 => WitseeReply(HttpStatusCode.OK, otherSession),
                ArchiveSessionsPath + "/103" when stage > 0 => WitseeReply(HttpStatusCode.OK, otherSession),
                ArchiveSessionsPath + "/101/throws" when stage < 2 && query.Count == 0 => WitseeReply(HttpStatusCode.OK, """
                    {"totalCount":2,"nextCursor":"throws+later","items":[
                        {"id":11,"bowlingSessionId":101,"throwNumber":1,"releaseRpm":0}
                    ]}
                    """),
                ArchiveSessionsPath + "/101/throws" when stage < 2 && query["cursor"].ToString() == "throws+later" =>
                    WitseeReply(HttpStatusCode.OK, """{"totalCount":2,"items":[{"id":12,"bowlingSessionId":101,"throwNumber":2}]}"""),
                ArchiveSessionsPath + "/101/throws" when stage == 2 => WitseeReply(HttpStatusCode.OK,
                    """{"items":[{"id":11,"bowlingSessionId":101,"throwNumber":1}]}"""),
                ArchiveSessionsPath + "/102/throws" when stage == 0 => WitseeReply(HttpStatusCode.OK,
                    """{"items":[{"id":21,"bowlingSessionId":102,"throwNumber":1,"ballReleaseSpeedMs":7.5}]}"""),
                ArchiveSessionsPath + "/103/throws" when stage > 0 => WitseeReply(HttpStatusCode.OK,
                    """{"items":[{"id":31,"bowlingSessionId":103,"throwNumber":1}]}"""),
                ArchiveThrowsPath + "/11" when stage < 2 => WitseeReply(HttpStatusCode.OK,
                    """{"id":11,"bowlingSessionId":101,"axisTilt":0,"loft":1.25}"""),
                ArchiveThrowsPath + "/11" => WitseeReply(HttpStatusCode.OK, """{"id":11,"bowlingSessionId":101,"loft":1.5}"""),
                ArchiveThrowsPath + "/12" => WitseeReply(HttpStatusCode.OK, """{"id":12,"bowlingSessionId":101}"""),
                ArchiveThrowsPath + "/21" => WitseeReply(HttpStatusCode.OK, """{"id":21,"bowlingSessionId":102}"""),
                ArchiveThrowsPath + "/31" => WitseeReply(HttpStatusCode.OK, """{"id":31,"bowlingSessionId":103}"""),
                ArchiveThrowsPath + "/11/visualisation" when stage == 0 => WitseeReply(HttpStatusCode.Forbidden),
                ArchiveThrowsPath + "/11/visualisation" when stage == 2 => WitseeReply(HttpStatusCode.NotFound),
                ArchiveThrowsPath + "/11/visualisation" => ArchiveVisualization(101, 11),
                ArchiveThrowsPath + "/12/visualisation" => ArchiveVisualization(101, 12),
                ArchiveThrowsPath + "/21/visualisation" => ArchiveVisualization(102, 21),
                ArchiveThrowsPath + "/31/visualisation" => ArchiveVisualization(103, 31),
                _ => throw new InvalidOperationException($"Unexpected archive test request to {uri.AbsolutePath}.")
            });
        }

        string userId;
        string sourceId;
        using (var app = new AccountApp(_storage.FullName, Reply))
        using (var admin = CreateClient(app))
        {
            await CreateAndSignInAdminAsync(admin);
            using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
            Assert.Equal(SettingsPath, GetLocalRedirect(saved));

            using var initial = await PostArchiveImportAsync(admin);
            Assert.Equal(SettingsPath, GetLocalRedirect(initial));
            var settings = await admin.GetStringAsync(SettingsPath);
            Assert.Contains("2 sessions", settings);
            Assert.Contains("3 throws saved in Companion.", settings);
            Assert.Contains("The latest import was incomplete.", settings);

            await using var scope = app.Services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            userId = (await users.FindByNameAsync("localAdmin"))!.Id;
            var source = await database.ArchiveSources.AsNoTracking().SingleAsync();
            sourceId = source.Id;
            var store = scope.ServiceProvider.GetRequiredService<ArchiveStore>();
            var league = (await store.ReadSessionAsync(userId, sourceId, 101, default))!;
            Assert.Equal(2, league.Throws.Count);
            Assert.Equal(0, league.Throws[0].Summary.ReportedReleaseRpm);
            Assert.Null(league.Throws[0].Summary.ReportedAxisTilt);
            Assert.Equal(0, league.Throws[0].Calculation!.ReportedAxisTilt);
            Assert.Null(league.Throws[0].Visualization);
            Assert.Null(await store.ReadSessionAsync("another-user", sourceId, 101, default));

            stage = 1;
            requests.Clear();
            using var repeated = await PostArchiveImportAsync(admin);
            Assert.Equal(SettingsPath, GetLocalRedirect(repeated));
            Assert.Contains(ArchiveThrowsPath + "/11/visualisation", requests);
            Assert.DoesNotContain(ArchiveThrowsPath + "/11", requests);
            Assert.DoesNotContain(ArchiveSessionsPath + "/101/throws", requests);
            Assert.DoesNotContain(ArchiveSessionsPath + "/102", requests);
            var counts = await store.ReadSummaryAsync(userId, default);
            Assert.Equal(3, counts.Sessions);
            Assert.Equal(4, counts.Throws);
            Assert.NotNull(counts.LastSuccessfulImportAtUtc);
            Assert.False(counts.LastImportIncomplete);

            stage = 2;
            using var recheck = await PostArchiveImportAsync(admin, recheck: true);
            Assert.Equal(SettingsPath, GetLocalRedirect(recheck));
            var updated = (await store.ReadSessionAsync(userId, sourceId, 101, default))!;
            Assert.Equal(2, updated.Throws.Count);
            Assert.Equal(42, updated.Session.OilPatternLength);
            Assert.Equal(1, updated.Throws[0].Summary.ThrowNumber);
            Assert.Equal(0, updated.Throws[0].Summary.ReportedReleaseRpm);
            Assert.Equal(0, updated.Throws[0].Calculation!.ReportedAxisTilt);
            Assert.Equal(1.5, updated.Throws[0].Calculation!.Loft);
            Assert.NotNull(updated.Throws[0].Visualization);
            Assert.Equal(12, updated.Throws[1].Summary.Id);

            using var removedToken = await PostWitseeSettingsAsync(admin, "Remove");
            Assert.Equal(SettingsPath, GetLocalRedirect(removedToken));
        }

        using var restarted = new AccountApp(_storage.FullName, (_, _) =>
            throw new InvalidOperationException("Reading imported history must not call Witsee."));
        await using var reopened = restarted.Services.CreateAsyncScope();
        var archive = reopened.ServiceProvider.GetRequiredService<ArchiveStore>();
        var practice = (await archive.ReadSessionAsync(userId, sourceId, 102, default))!;
        Assert.Equal("Practice", practice.Session.Name);
        var archived = Assert.Single(practice.Throws);
        Assert.Equal(7.5, archived.Summary.ReportedBallReleaseSpeedMs);
        Assert.Equal(2.5, Assert.Single(archived.Visualization!.Values).ReportedPositionZ);
    }

    [Fact]
    public async Task ResavingTheSameCredentialKeepsItsArchiveAndReplacementStartsASeparateSource()
    {
        const string replacementToken = "different-witsee-account";
        using var app = new AccountApp(_storage.FullName, (request, _) =>
        {
            var title = request.Headers.Authorization?.Parameter == replacementToken ? "Second source" : "First source";
            var session = $$"""{"id":101,"name":"{{title}}","throwsCount":0}""";
            return Task.FromResult(request.RequestUri!.AbsolutePath switch
            {
                ArchiveSessionsPath => WitseeReply(HttpStatusCode.OK, $$"""{"items":[{{session}}]}"""),
                ArchiveSessionsPath + "/101" => WitseeReply(HttpStatusCode.OK, session),
                ArchiveSessionsPath + "/101/throws" => WitseeReply(HttpStatusCode.OK),
                _ => throw new InvalidOperationException("Unexpected credential-source test request.")
            });
        });
        using var admin = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);

        foreach (var token in new[] { AdminWitseeToken, AdminWitseeToken, replacementToken })
        {
            using var saved = await PostWitseeSettingsAsync(admin, "Save", token);
            Assert.Equal(SettingsPath, GetLocalRedirect(saved));
            using var imported = await PostArchiveImportAsync(admin);
            Assert.Equal(SettingsPath, GetLocalRedirect(imported));
        }

        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var sources = await database.ArchiveSources.AsNoTracking().ToListAsync();
        Assert.Equal(2, sources.Count);
        var store = scope.ServiceProvider.GetRequiredService<ArchiveStore>();
        var first = await store.ReadSessionAsync(sources[0].UserId, sources[0].Id, 101, default);
        var second = await store.ReadSessionAsync(sources[1].UserId, sources[1].Id, 101, default);
        Assert.Equal(new[] { "First source", "Second source" }, new[] { first!.Session.Name, second!.Session.Name }.Order());
    }

    private static HttpResponseMessage ArchiveVisualization(int sessionId, int throwId) =>
        WitseeReply(HttpStatusCode.OK,
            $$"""{"bowlingSessionId":{{sessionId}},"calculationsOutputId":{{throwId}},"values":[{"positionX":0,"positionY":0,"positionZ":2.5}]}""");

    private static async Task<HttpResponseMessage> PostArchiveImportAsync(HttpClient client, bool recheck = false)
    {
        var token = await ReadFormTokenAsync(client, SettingsPath);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["recheck"] = recheck ? "true" : "false"
        });
        return await client.PostAsync(SettingsPath + "?handler=Import", form);
    }
}
