using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    private const string BaselinePath = "/?handler=Baseline";
    private const string BaselineSessionsPath = "/api/integrations/v1/bowling-sessions";

    [Fact]
    public async Task BaselineWeightsSessionsEquallyAndRemembersEachAccountsExclusions()
    {
        var requests = new ConcurrentQueue<(string Path, string? Token)>();
        Task<HttpResponseMessage> Reply(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            requests.Enqueue((path, request.Headers.Authorization?.Parameter));

            return Task.FromResult(path switch
            {
                BaselineSessionsPath => WitseeReply(HttpStatusCode.OK, """
                    {"totalCount":3,"nextCursor":"another-page","items":[
                      {"id":101,"name":"League","createdAt":"2026-11-22T12:45:00Z","throwsCount":3},
                      {"id":102,"name":"Practice","createdAt":"2026-11-20T12:45:00Z","throwsCount":1}
                    ]}
                    """),
                BaselineSessionsPath + "/101" => WitseeReply(HttpStatusCode.OK, """
                    {"id":101,"name":"League","createdAt":"2026-11-22T12:45:00Z","throwsCount":3}
                    """),
                BaselineSessionsPath + "/102" => WitseeReply(HttpStatusCode.OK, """
                    {"id":102,"name":"Practice","createdAt":"2026-11-20T12:45:00Z","throwsCount":1}
                    """),
                BaselineSessionsPath + "/101/throws" => WitseeReply(HttpStatusCode.OK, """
                    {"items":[
                      {"id":2,"bowlingSessionId":101,"throwNumber":2,"releaseRpm":100},
                      {"id":1,"bowlingSessionId":101,"throwNumber":1,"releaseRpm":0},
                      {"id":3,"bowlingSessionId":101,"throwNumber":3,"releaseRpm":null}
                    ]}
                    """),
                BaselineSessionsPath + "/102/throws" => WitseeReply(HttpStatusCode.OK, """
                    {"items":[{"id":4,"bowlingSessionId":102,"throwNumber":1,"releaseRpm":250}]}
                    """),
                _ => throw new InvalidOperationException($"Unexpected baseline request {path}.")
            });
        }

        using (var app = new AccountApp(_storage.FullName, Reply))
        using (var admin = CreateClient(app))
        using (var member = CreateClient(app))
        {
            await CreateAndSignInAdminAsync(admin);
            using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
            Assert.Equal(SettingsPath, GetLocalRedirect(saved));
            requests.Clear();

            var cards = await admin.GetStringAsync("/");
            Assert.Contains("League", cards);
            Assert.Contains("Practice", cards);
            Assert.Equal(BaselineSessionsPath, Assert.Single(requests).Path);

            var dashboard = await admin.GetStringAsync(BaselinePath);
            Assert.Contains("Some history is missing.", dashboard);
            var rpm = BaselineRpmPanel(dashboard);
            Assert.Contains("<strong>150</strong>", rpm);
            Assert.True(rpm.IndexOf("Practice", StringComparison.Ordinal) < rpm.IndexOf("League", StringComparison.Ordinal));
            Assert.Contains("data-point-value=\"50\"", rpm);

            var details = await admin.GetStringAsync("/Sessions/101");
            Assert.Contains("aria-checked=\"true\"", details);
            var sessionRpm = BaselineRpmPanel(details);
            Assert.Contains("<strong>50</strong>", sessionRpm);
            Assert.Contains("data-point-value=\"0\"", sessionRpm);
            Assert.Contains("<td>Unavailable</td>", sessionRpm);
            Assert.Equal(1, requests.Count(item => item.Path == BaselineSessionsPath + "/101/throws"));

            using var excluded = await SetBaselineInclusionAsync(admin, 101, false);
            Assert.Equal("/Sessions/101", GetLocalRedirect(excluded));
            var afterExclusion = BaselineRpmPanel(await admin.GetStringAsync(BaselinePath));
            Assert.Contains("<strong>250</strong>", afterExclusion);
            Assert.DoesNotContain("League", afterExclusion);
            Assert.Contains("League", await admin.GetStringAsync("/"));
            var excludedDetails = await admin.GetStringAsync("/Sessions/101");
            Assert.Contains("aria-checked=\"false\"", excludedDetails);
            Assert.Contains("<strong>50</strong>", BaselineRpmPanel(excludedDetails));

            await using (var scope = app.Services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
                Assert.True((await users.CreateAsync(new IdentityUser("member"), Password)).Succeeded);
            }

            using var memberLogin = await SignInAsync(member, "member", "/");
            Assert.Equal("/", GetLocalRedirect(memberLogin));
            using var memberToken = await PostWitseeSettingsAsync(member, "Save", MemberWitseeToken);
            Assert.Equal(SettingsPath, GetLocalRedirect(memberToken));
            Assert.Contains("<strong>150</strong>", BaselineRpmPanel(await member.GetStringAsync(BaselinePath)));
            Assert.Contains(requests, item => item.Path == BaselineSessionsPath + "/101/throws" && item.Token == MemberWitseeToken);
        }

        using var restarted = new AccountApp(_storage.FullName, Reply);
        using var returningAdmin = CreateClient(restarted);
        using var login = await SignInAsync(returningAdmin, "localAdmin", "/");
        Assert.Equal("/", GetLocalRedirect(login));
        Assert.Contains("<strong>250</strong>", BaselineRpmPanel(await returningAdmin.GetStringAsync(BaselinePath)));
        using var lastExclusion = await SetBaselineInclusionAsync(returningAdmin, 102, false);
        Assert.Equal("/Sessions/102", GetLocalRedirect(lastExclusion));
        Assert.Contains("No sessions are included in the baseline.", await returningAdmin.GetStringAsync(BaselinePath));

        using var included = await SetBaselineInclusionAsync(returningAdmin, 101, true);
        Assert.Equal("/Sessions/101", GetLocalRedirect(included));
        Assert.Contains("<strong>50</strong>", BaselineRpmPanel(await returningAdmin.GetStringAsync(BaselinePath)));
    }

    private static string BaselineRpmPanel(string html)
    {
        var start = html.IndexOf("data-baseline-metric=\"release-rpm\"", StringComparison.Ordinal);
        Assert.True(start >= 0, "The Release RPM progression panel was missing.");
        var end = html.IndexOf("data-baseline-metric=", start + 1, StringComparison.Ordinal);
        return end < 0 ? html[start..] : html[start..end];
    }

    private static async Task<HttpResponseMessage> SetBaselineInclusionAsync(
        HttpClient client, long sessionId, bool included)
    {
        var path = $"/Sessions/{sessionId}";
        var token = await ReadFormTokenAsync(client, path);
        using var fields = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["included"] = included ? "true" : "false"
        });
        return await client.PostAsync(path + "?handler=Baseline", fields);
    }
}
