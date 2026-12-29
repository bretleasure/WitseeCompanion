using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using WitseeCompanion.Web.Sessions;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    private const string BallPhotoUrl = "/Sessions/BallPhoto/library/301";

    [Fact]
    public async Task ArchivedSessionPagesAndSavedVisualizationsNeedNoWitseeRequests()
    {
        var requests = new ConcurrentQueue<string>();
        using var app = new AccountApp(_storage.FullName, (request, _) =>
        {
            requests.Enqueue(request.RequestUri!.AbsolutePath);
            return Task.FromResult(SessionFixtureReply(request));
        }, showThrowVisualizationPreviews: true);
        using var admin = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
        Assert.Equal(SettingsPath, GetLocalRedirect(saved));
        await ImportArchiveAsync(admin);
        using var disconnected = await PostWitseeSettingsAsync(admin, "Remove");
        Assert.Equal(SettingsPath, GetLocalRedirect(disconnected));
        requests.Clear();

        var index = await admin.GetStringAsync("/");
        Assert.Contains("Saturday league", index);
        Assert.Contains("Nov 22, 2026", index);
        Assert.Contains("data-session-stat=\"throw-count\"", index);
        Assert.Contains("Back-up ball practice", index);
        Assert.Contains("Session without ball metadata", index);
        Assert.True(index.IndexOf("Saturday league", StringComparison.Ordinal) <
            index.IndexOf("Back-up ball practice", StringComparison.Ordinal));
        Assert.Contains("handler=CardPreview", index);
        Assert.Contains("data-session-stat=\"release-speed\"", index);
        Assert.Contains("data-session-stat=\"release-rpm\"", index);
        Assert.Empty(requests);

        var card = await admin.GetFromJsonAsync<SessionCardPreview>("/Sessions/101?handler=CardPreview");
        Assert.NotNull(card);
        var multiBall = card.Balls;
        Assert.Equal(new[] { "Phase II", "Spare Ball" }, multiBall.Select(ball => ball.Name));
        Assert.All(multiBall, ball => Assert.Null(ball.PhotoUrl));
        Assert.Equal(new[]
        {
            new SessionCardStat("throw-count", "3", null),
            new SessionCardStat("release-rpm", "250", null),
            new SessionCardStat("release-speed", "18.79", "mph")
        }, card.Stats);
        Assert.Empty(requests);

        var detail = await admin.GetStringAsync("/Sessions/102");
        Assert.Contains("Back-up ball practice", detail);
        Assert.Contains("Phase II", detail);
        Assert.Contains("1 throw", detail);
        var unknownCard = await admin.GetFromJsonAsync<SessionCardPreview>("/Sessions/103?handler=CardPreview");
        Assert.NotNull(unknownCard);
        Assert.Equal("Unknown ball", Assert.Single(unknownCard.Balls).Name);
        Assert.All(unknownCard.Stats.Where(stat => stat.Key != "throw-count"), stat => Assert.Null(stat.Value));

        var throwPage = await admin.GetStringAsync("/Sessions/101/Throws/1");
        Assert.Contains("Throw #1", throwPage);
        Assert.Contains("Release RPM", throwPage);
        Assert.Contains("250", throwPage);
        Assert.Contains("Axis rotation", throwPage);
        Assert.DoesNotContain("Axis tilt", throwPage);
        Assert.Contains("<h3>Approach and swing</h3>", throwPage);
        Assert.Contains("<h3>Top view</h3>", throwPage);
        Assert.Contains("Height relative to lane contact (ft)", throwPage);
        var chartData = Regex.Match(throwPage, "data-trajectory=\"([^\"]+)\"").Groups[1].Value;
        Assert.Contains("Peak swing height", throwPage);
        Assert.Contains("Loft distance", throwPage);
        Assert.Contains("Roll settles", throwPage);
        using var track = JsonDocument.Parse(WebUtility.HtmlDecode(chartData));
        var data = track.RootElement;
        var points = data.GetProperty("points").Deserialize<TrajectoryPoint[]>(JsonSerializerOptions.Web)!;
        Assert.Equal(9, points.Length);
        Assert.Equal(1, data.GetProperty("swingPeak").GetInt32());
        Assert.Equal(2, data.GetProperty("release").GetInt32());
        Assert.Equal(4, data.GetProperty("firstContact").GetInt32());
        Assert.Equal(6, data.GetProperty("rollStart").GetInt32());
        Assert.Equal(0.95 / 0.3048, points[1].Height, precision: 4);
        Assert.Equal(0.18 / 0.3048, points[2].Height, precision: 4);
        Assert.Equal(0.009 / 0.3048, points[5].Height, precision: 4);
        Assert.Equal(18 / 0.3048, points[^1].DownLane, precision: 4);
        Assert.Equal(0.45 / 0.3048, points[^1].Lateral, precision: 4);
        Assert.All(points.Skip(6), point => Assert.Equal(0, point.Height));

        var missingVisualization = await admin.GetStringAsync("/Sessions/101/Throws/2");
        Assert.Contains("Spare Ball", missingVisualization);
        Assert.Contains("too few usable position samples", missingVisualization);
        Assert.DoesNotContain("Top view", missingVisualization);

        var unscaled = await admin.GetStringAsync("/Sessions/101/Throws/3");
        Assert.Contains("raw position units", unscaled);
        Assert.Contains("Height relative to starting point", unscaled);

        using var otherSessionThrow = await admin.GetAsync("/Sessions/101/Throws/4");
        Assert.Equal(HttpStatusCode.NotFound, otherSessionThrow.StatusCode);
        Assert.Empty(requests);

        using var missing = await admin.GetAsync("/Sessions/999");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task ThrowDetailsSkipVisualizationPreviewsByDefault()
    {
        var requests = new ConcurrentQueue<string>();
        using var app = new AccountApp(_storage.FullName, (request, _) =>
        {
            requests.Enqueue(request.RequestUri!.AbsolutePath);
            return Task.FromResult(SessionFixtureReply(request));
        });
        using var admin = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
        Assert.Equal(SettingsPath, GetLocalRedirect(saved));
        await ImportArchiveAsync(admin);

        var details = await admin.GetStringAsync("/Sessions/101/Throws/1");
        Assert.Contains("<h2 id=\"throw-measurements-heading\">Measurements</h2>", details);
        Assert.Contains("<dt>Swing height (ft/in)</dt>", details);
        Assert.Contains("/api/integrations/v1/throws/1/visualisation", requests);
        requests.Clear();
        await admin.GetStringAsync("/Sessions/101/Throws/1");
        Assert.Empty(requests);
        Assert.DoesNotContain("data-trajectory", details);
        Assert.DoesNotContain("throw-trajectory.js", details);
        Assert.DoesNotContain("Ball path", details);
    }

    [Theory]
    [InlineData(false, 12)]
    [InlineData(true, 12)]
    [InlineData(true, 11)]
    public async Task SessionViewsWarnWhenPaginatedThrowsAreMissing(bool repeatCursor, int importedCount)
    {
        const string sessionsPath = "/api/integrations/v1/bowling-sessions";
        const string sessionPath = sessionsPath + "/501";
        const string cursor = "next+10/==";
        const string summary = """{"id":501,"name":"League night","throwsCount":12}""";
        var partial = importedCount < 12;
        var average = partial ? "127.27" : "150";
        var continuationRequests = 0;

        using var app = new AccountApp(_storage.FullName, (request, _) =>
        {
            Assert.Equal(AdminWitseeToken, request.Headers.Authorization?.Parameter);
            var uri = request.RequestUri!;
            switch (uri.AbsolutePath)
            {
                case sessionsPath:
                    return Task.FromResult(WitseeReply(HttpStatusCode.OK, $$"""{"items":[{{summary}}]}"""));

                case sessionPath:
                    return Task.FromResult(WitseeReply(HttpStatusCode.OK, summary));

                case sessionPath + "/throws":
                    var secondPage = uri.Query.Length > 0;
                    if (secondPage)
                    {
                        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
                        Assert.Equal(cursor, query["cursor"].ToString());
                        Assert.Equal(1, Interlocked.Increment(ref continuationRequests));
                    }

                    var items = (secondPage ? Enumerable.Range(10, importedCount - 9) : Enumerable.Range(1, 10))
                        .Select(number => new
                        {
                            id = number,
                            bowlingSessionId = 501,
                            throwNumber = number,
                            releaseRpm = number > 10 ? 400 : 100
                        });
                    var body = JsonSerializer.Serialize(new
                    {
                        items,
                        totalCount = 12,
                        nextCursor = !secondPage || repeatCursor ? cursor : null
                    });
                    return Task.FromResult(WitseeReply(HttpStatusCode.OK, body));

                default:
                    Assert.StartsWith(ArchiveThrowsPath + "/", uri.AbsolutePath);
                    if (long.TryParse(uri.Segments[^1], out var throwId))
                    {
                        return Task.FromResult(WitseeReply(HttpStatusCode.OK, $$"""{"id":{{throwId}}}"""));
                    }
                    return Task.FromResult(WitseeReply(HttpStatusCode.NotFound));
            }
        });
        using var admin = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
        Assert.Equal(SettingsPath, GetLocalRedirect(saved));
        await ImportArchiveAsync(admin);

        var details = await admin.GetStringAsync("/Sessions/501");
        Assert.Equal(importedCount, Regex.Matches(details, "/Sessions/501/Throws/\\d+\\?sourceId=").Count);
        Assert.Contains($"<strong>{average}</strong>", BaselineRpmPanel(details));
        Assert.Equal(partial, details.Contains("Some sessions are partially imported.", StringComparison.Ordinal));

        var throwPage = await admin.GetStringAsync($"/Sessions/501/Throws/{importedCount}");
        Assert.Contains($"Throw #{importedCount}", throwPage);
        var baseline = await admin.GetStringAsync(BaselinePath);
        Assert.Contains($"<strong>{average}</strong>", BaselineRpmPanel(baseline));
        Assert.Equal(partial, baseline.Contains("Some sessions are partially imported.", StringComparison.Ordinal));
        Assert.Equal(1, continuationRequests);
    }

    [Fact]
    public async Task BallPhotosAreValidatedPrivateAndReusedAcrossSessions()
    {
        using var app = new AccountApp(_storage.FullName, (request, _) => Task.FromResult(SessionFixtureReply(request)));
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
        Assert.Equal(SettingsPath, GetLocalRedirect(saved));
        await ImportArchiveAsync(admin);

        using var invalid = await UploadBallPhotoAsync(admin, "301", Encoding.UTF8.GetBytes("not an image"));
        Assert.Equal("/Settings/Balls", GetLocalRedirect(invalid));
        Assert.Contains("Choose a valid JPEG, PNG, or WebP", await admin.GetStringAsync("/Settings/Balls"));

        using var invalidBall = await UploadBallPhotoAsync(admin, "999", PhotoPng());
        Assert.Equal(HttpStatusCode.NotFound, invalidBall.StatusCode);

        using var uploaded = await UploadBallPhotoAsync(admin, "301", PhotoPng());
        Assert.Equal("/Settings/Balls", GetLocalRedirect(uploaded));
        Assert.Contains("Ball photo saved.", await admin.GetStringAsync("/Settings/Balls"));
        var savedSession = await admin.GetStringAsync("/Sessions/101");
        var header = Regex.Match(savedSession, @"<header class=""session-detail-heading"">.*?</header>", RegexOptions.Singleline).Value;
        Assert.Contains("alt=\"Phase II\" title=\"Phase II\"", header);
        Assert.DoesNotContain("Replace photo", savedSession);
        var throws = Regex.Match(savedSession, @"<table[^>]*data-throws-table[^>]*>.*?</table>", RegexOptions.Singleline).Value;
        Assert.Equal(2, Regex.Matches(throws, Regex.Escape(BallPhotoUrl + "?sourceId=")).Count);
        Assert.Contains("alt=\"Phase II\" title=\"Phase II\"", throws);
        Assert.DoesNotContain("<td>Phase II</td>", throws);
        Assert.Contains("<td>Spare Ball</td>", throws);

        var otherSession = Assert.Single(await ReadBallPreviewAsync(admin, 102));
        Assert.StartsWith(BallPhotoUrl + "?sourceId=", otherSession.PhotoUrl);
        using var image = await admin.GetAsync(BallPhotoUrl);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType?.MediaType);
        Assert.True(image.Headers.CacheControl?.NoStore);
        using var thumbnail = SKBitmap.Decode(await image.Content.ReadAsByteArrayAsync());
        Assert.Equal(8, thumbnail.Width);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            Assert.True((await users.CreateAsync(new IdentityUser("member"), Password)).Succeeded);
        }

        using var login = await SignInAsync(member, "member", "/");
        Assert.Equal("/", GetLocalRedirect(login));
        using var memberToken = await PostWitseeSettingsAsync(member, "Save", MemberWitseeToken);
        Assert.Equal(SettingsPath, GetLocalRedirect(memberToken));
        await ImportArchiveAsync(member);
        Assert.Null(Assert.Single(await ReadBallPreviewAsync(member, 102)).PhotoUrl);
        using var memberPhoto = await member.GetAsync(BallPhotoUrl);
        Assert.Equal(HttpStatusCode.NotFound, memberPhoto.StatusCode);

        const string manager = "/Settings/Balls";
        var managementPage = await admin.GetStringAsync(manager);
        Assert.Single(Regex.Matches(managementPage, "<h2>Phase II</h2>"));
        var ownerPhotoUrl = new Uri(admin.BaseAddress!, otherSession.PhotoUrl);
        var sourceId = QueryHelpers.ParseQuery(ownerPhotoUrl.Query)["sourceId"].ToString();
        var editPath = QueryHelpers.AddQueryString(manager, new Dictionary<string, string?>
        {
            ["sourceId"] = sourceId,
            ["kind"] = "library",
            ["ballId"] = "301"
        });

        async Task<HttpResponseMessage> EditBallAsync(HttpClient client, string action, string? color = null)
        {
            var token = await ReadFormTokenAsync(client, manager);
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["action"] = action,
                ["color"] = color ?? ""
            });
            return await client.PostAsync(editPath, form);
        }

        using var forged = await EditBallAsync(member, "save-color", "red");
        Assert.Equal(HttpStatusCode.NotFound, forged.StatusCode);

        using var colored = await EditBallAsync(admin, "save-color", "teal");
        Assert.Equal(manager, GetLocalRedirect(colored));
        using var removed = await EditBallAsync(admin, "remove-photo");
        Assert.Equal(manager, GetLocalRedirect(removed));
        var restored = Assert.Single(await ReadBallPreviewAsync(admin, 102));
        Assert.Null(restored.PhotoUrl);
        Assert.Equal("teal", restored.Color);
        var restoredSession = await admin.GetStringAsync("/Sessions/101");
        Assert.Contains("class=\"session-ball-list\"", restoredSession);
        Assert.DoesNotContain("data-ball-color=\"teal\"", restoredSession);
        Assert.Contains("<td>Phase II</td>", restoredSession);

        using var uploadForm = new MultipartFormDataContent
        {
            { new StringContent(await ReadFormTokenAsync(admin, manager)), "__RequestVerificationToken" },
            { new StringContent("upload"), "action" },
            { new ByteArrayContent(PhotoPng()), "photo", "ball.png" }
        };
        using var managedUpload = await admin.PostAsync(editPath, uploadForm);
        Assert.Equal(manager, GetLocalRedirect(managedUpload));
        Assert.Equal(otherSession.PhotoUrl, Assert.Single(await ReadBallPreviewAsync(admin, 102)).PhotoUrl);

        using var reset = await EditBallAsync(admin, "reset-color");
        Assert.Equal(manager, GetLocalRedirect(reset));
        Assert.Null(Assert.Single(await ReadBallPreviewAsync(admin, 102)).Color);
    }

    [Fact]
    public async Task ThrowColumnPreferencesFollowTheSignedInAccountAcrossSessions()
    {
        using var app = new AccountApp(_storage.FullName, (request, _) => Task.FromResult(SessionFixtureReply(request)));
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        using var saved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
        Assert.Equal(SettingsPath, GetLocalRedirect(saved));
        await ImportArchiveAsync(admin);

        var defaults = new[] { "ball", "release-speed", "release-rpm", "axis-rotation", "axis-tilt" };
        var original = await admin.GetStringAsync("/Sessions/101");
        Assert.Equal(defaults, ReadThrowHeaders(original));
        Assert.Contains("/Sessions/101/Throws/1", original);
        Assert.Contains("Unavailable", original);

        using var changed = await PostThrowColumnsAsync(admin, "SaveColumns",
            "axis-tilt", "ball", "unknown-column", "release-rpm", "ball");
        Assert.Equal("/Sessions/101", GetLocalRedirect(changed));
        Assert.Equal("#throws", new Uri(new Uri("https://localhost"), changed.Headers.Location!).Fragment);
        var customized = await admin.GetStringAsync("/Sessions/102");
        Assert.Equal(new[] { "axis-tilt", "ball", "release-rpm" }, ReadThrowHeaders(customized));
        Assert.DoesNotContain("unknown-column", customized);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            Assert.True((await users.CreateAsync(new IdentityUser("member"), Password)).Succeeded);
        }

        using var login = await SignInAsync(member, "member", "/");
        Assert.Equal("/", GetLocalRedirect(login));
        using var memberToken = await PostWitseeSettingsAsync(member, "Save", MemberWitseeToken);
        Assert.Equal(SettingsPath, GetLocalRedirect(memberToken));
        await ImportArchiveAsync(member);
        Assert.Equal(defaults, ReadThrowHeaders(await member.GetStringAsync("/Sessions/101")));

        using var reset = await PostThrowColumnsAsync(admin, "ResetColumns");
        Assert.Equal("/Sessions/101", GetLocalRedirect(reset));
        Assert.Equal(defaults, ReadThrowHeaders(await admin.GetStringAsync("/Sessions/101")));
    }

    [Fact]
    public async Task DisplayUnitsDefaultToImperialAndFollowTheAccountAcrossViewsAndRestarts()
    {
        using (var app = new AccountApp(_storage.FullName, (request, _) => Task.FromResult(SessionFixtureReply(request))))
        using (var admin = CreateClient(app))
        using (var member = CreateClient(app))
        {
            await CreateAndSignInAdminAsync(admin);
            Assert.Contains("value=\"Imperial\" selected=\"selected\"", await admin.GetStringAsync(SettingsPath));
            using var token = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
            Assert.Equal(SettingsPath, GetLocalRedirect(token));
            await ImportArchiveAsync(admin);

            using var columns = await PostThrowColumnsAsync(admin, "SaveColumns",
                "release-speed", "release-height", "approach-time", "release-rpm");
            Assert.Equal("/Sessions/101", GetLocalRedirect(columns));

            var imperial = await admin.GetStringAsync("/Sessions/101");
            Assert.Contains("data-column=\"release-speed\">Release speed (mph)</th>", imperial);
            Assert.Contains("<td>18.79</td>", imperial);
            Assert.Contains("data-column=\"release-height\">Release height (ft/in)</th>", imperial);
            Assert.Contains("data-column=\"approach-time\">Approach time (s)</th>", imperial);
            Assert.Contains("<td>7-1/16\"</td>", WebUtility.HtmlDecode(imperial));
            Assert.Contains("data-point-value=\"18.79", imperial);
            var imperialThrow = WebUtility.HtmlDecode(await admin.GetStringAsync("/Sessions/101/Throws/1"));
            Assert.Contains("<dt>Loft (ft/in)</dt>", imperialThrow);
            Assert.Contains("<dd>4' 1-3/16\"</dd>", imperialThrow);
            Assert.Contains("<dt>PAP right (ft/in)</dt>", imperialThrow);
            Assert.Contains("<dd>2\"</dd>", imperialThrow);

            (string Label, string Value)[] imperialMeasurements =
            [
                ("Swing height (ft/in)", "3' 1-3/8\""),
                ("Release height (ft/in)", "7-1/16\""),
                ("Skid distance (ft/in)", "41' 8\""),
                ("Hook distance (ft/in)", "13' 5-7/16\""),
                ("Roll distance (ft/in)", "0\""),
                ("Approach length (ft/in)", "12' 1/8\""),
                ("Downswing time (s)", "0.42"),
                ("Approach time (s)", "2.35"),
                ("Pushaway time (s)", "1.15"),
                ("Backswing time (s)", "0.68"),
                ("Release RPM", "250")
            ];
            foreach (var (label, value) in imperialMeasurements)
            {
                Assert.Matches($"<dt>{Regex.Escape(label)}</dt>\\s*<dd>{Regex.Escape(value)}</dd>", imperialThrow);
            }

            Assert.Contains("<strong>7-1/16\"</strong>", WebUtility.HtmlDecode(imperial));
            Assert.Contains("data-feet-and-inches=\"true\"", imperial);

            using var saved = await PostDisplayUnitsAsync(admin, "Metric");
            Assert.Equal(SettingsPath, GetLocalRedirect(saved));
            await ImportArchiveAsync(admin);
            using var invalid = await PostDisplayUnitsAsync(admin, "99");
            Assert.Contains("Choose Imperial or Metric units.", await invalid.Content.ReadAsStringAsync());

            var metric = await admin.GetStringAsync("/Sessions/101");
            Assert.Contains("data-column=\"release-speed\">Release speed (km/h)</th>", metric);
            Assert.Contains("<td>30.24</td>", metric);
            var card = await admin.GetFromJsonAsync<SessionCardPreview>("/Sessions/101?handler=CardPreview");
            Assert.NotNull(card);
            Assert.Contains(new SessionCardStat("release-speed", "30.24", "km/h"), card.Stats);
            var metricThrow = await admin.GetStringAsync("/Sessions/101/Throws/1");
            Assert.Contains("<dt>Loft (m)</dt>", metricThrow);
            Assert.Contains("<dd>1.25</dd>", metricThrow);
            Assert.Contains("<dt>PAP right (mm)</dt>", metricThrow);
            Assert.Matches(@"<dt>Release height \(m\)</dt>\s*<dd>0\.18</dd>", metricThrow);
            Assert.Matches(@"<dt>Downswing time \(s\)</dt>\s*<dd>0\.42</dd>", metricThrow);
            Assert.Matches(@"<dt>Release RPM</dt>\s*<dd>250</dd>", metricThrow);

            await using (var scope = app.Services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
                Assert.True((await users.CreateAsync(new IdentityUser("member"), Password)).Succeeded);
            }

            using var login = await SignInAsync(member, "member", "/");
            Assert.Equal("/", GetLocalRedirect(login));
            Assert.Contains("value=\"Imperial\" selected=\"selected\"", await member.GetStringAsync(SettingsPath));
        }

        using var restarted = new AccountApp(_storage.FullName, (request, _) => Task.FromResult(SessionFixtureReply(request)));
        using var returningAdmin = CreateClient(restarted);
        using var returningLogin = await SignInAsync(returningAdmin, "localAdmin", "/");
        Assert.Equal("/", GetLocalRedirect(returningLogin));
        var baseline = await returningAdmin.GetStringAsync("/?handler=Baseline");
        Assert.Contains("Release speed (km/h)", baseline);
        Assert.Contains("<strong>30.24</strong>", baseline);
        Assert.Contains("Release height (m)", baseline);
        Assert.Contains("<strong>0.18</strong>", baseline);
    }

    private static async Task<HttpResponseMessage> PostDisplayUnitsAsync(HttpClient client, string units)
    {
        var token = await ReadFormTokenAsync(client, SettingsPath);
        using var fields = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["unitSystem"] = units
        });
        return await client.PostAsync(SettingsPath + "?handler=SaveUnits", fields);
    }

    private static string[] ReadThrowHeaders(string page) =>
        Regex.Matches(page, "data-column=\"([^\"]+)\"").Select(match => match.Groups[1].Value).ToArray();

    private static async Task<HttpResponseMessage> PostThrowColumnsAsync(HttpClient client, string handler, params string[] keys)
    {
        var token = await ReadFormTokenAsync(client, "/Sessions/101");
        var fields = new List<KeyValuePair<string, string>> { new("__RequestVerificationToken", token) };
        fields.AddRange(keys.Select(key => new KeyValuePair<string, string>("columns", key)));
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync($"/Sessions/101?handler={handler}", content);
    }

    private static async Task<SessionBallPreview[]> ReadBallPreviewAsync(HttpClient client, long sessionId)
    {
        var json = await client.GetStringAsync($"/Sessions/{sessionId}?handler=BallPreview");
        return JsonSerializer.Deserialize<SessionBallPreview[]>(json, JsonSerializerOptions.Web)!;
    }

    private static async Task<HttpResponseMessage> UploadBallPhotoAsync(HttpClient client, string ballId, byte[] photo)
    {
        const string manager = "/Settings/Balls";
        var token = await ReadFormTokenAsync(client, manager);
        var page = await client.GetStringAsync(manager);
        var source = WebUtility.HtmlDecode(Regex.Match(page, @"action=""/Settings/Balls\?sourceId=([^&""]+)").Groups[1].Value);
        Assert.NotEmpty(source);
        using var form = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new StringContent("upload"), "action" },
            { new StringContent(source), "sourceId" },
            { new StringContent("library"), "kind" },
            { new StringContent(ballId), "ballId" },
            { new ByteArrayContent(photo), "photo", "ball.png" }
        };

        return await client.PostAsync(manager, form);
    }

    private static byte[] PhotoPng()
    {
        using var bitmap = new SKBitmap(8, 4);
        bitmap.Erase(SKColors.RoyalBlue);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private static HttpResponseMessage SessionFixtureReply(HttpRequestMessage request)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
        Assert.Contains(request.Headers.Authorization?.Parameter, new[] { AdminWitseeToken, MemberWitseeToken });

        return request.RequestUri?.AbsolutePath switch
        {
            "/api/integrations/v1/bowling-sessions" => WitseeReply(HttpStatusCode.OK, """
                {"items":[
                    {"id":102,"name":"Back-up ball practice","createdAt":"2026-11-20T12:45:00+00:00","throwsCount":1,"userBallsIds":[301]},
                    {"id":103,"name":"Session without ball metadata","createdAt":null,"throwsCount":1},
                    {"id":101,"name":"Saturday league","createdAt":"2026-11-22T12:45:00+00:00","throwsCount":3,"userBallsIds":[301,302]}
                ]}
                """),
            "/api/integrations/v1/bowling-sessions/101" => WitseeReply(HttpStatusCode.OK, """
                {"id":101,"name":"Saturday league","createdAt":"2026-11-22T12:45:00+00:00","throwsCount":3,"userBallsIds":[301,302]}
                """),
            "/api/integrations/v1/bowling-sessions/101/throws" => WitseeReply(HttpStatusCode.OK, """
                {"items":[
                    {"id":1,"bowlingSessionId":101,"throwNumber":1,"userBallId":301,"ballId":20,"userBallName":"Phase II","releaseRpm":250,"ballReleaseSpeedMs":8.4,"loft":1.25,"papRightMm":50.8,"axisRotate":0,"axisTilt":null},
                    {"id":2,"bowlingSessionId":101,"throwNumber":2,"userBallId":302,"ballId":21,"userBallName":"Spare Ball"},
                    {"id":3,"bowlingSessionId":101,"throwNumber":3,"ballId":20}
                ]}
                """),
            "/api/integrations/v1/bowling-sessions/102" => WitseeReply(HttpStatusCode.OK, """
                {"id":102,"name":"Back-up ball practice","createdAt":"2026-11-20T12:45:00+00:00","throwsCount":1,"userBallsIds":[301]}
                """),
            "/api/integrations/v1/bowling-sessions/102/throws" => WitseeReply(HttpStatusCode.OK, """
                {"items":[{"id":4,"bowlingSessionId":102,"throwNumber":1,"userBallId":301,"ballId":20,"userBallName":"Phase II"}]}
                """),
            "/api/integrations/v1/bowling-sessions/103" => WitseeReply(HttpStatusCode.OK, """
                {"id":103,"name":"Session without ball metadata","createdAt":null,"throwsCount":1}
                """),
            "/api/integrations/v1/bowling-sessions/103/throws" => WitseeReply(HttpStatusCode.OK, """
                {"items":[{"id":5,"bowlingSessionId":103}]}
                """),
            "/api/integrations/v1/throws/1" => WitseeReply(HttpStatusCode.OK, """
                {"id":1,"bowlingSessionId":101,"throwNumber":1,"swingStartPoint":1,"releasePoint":3,
                 "firstTouchDown":5,"secondTouchDown":7,"impactPoint":5,"totalBounce":2.35,
                 "releaseRpm":250,"loft":1.25,"swingHeight":0.95,"releaseHeight":0.18,
                 "skidDistance":12.7,"hookDistance":4.1,"rollDistance":0,"approachLength":3.66,
                 "downSwingTime":0.42,"approachTime":2.35,"pushawayTime":1.15,"backswingTime":0.68}
                """),
            "/api/integrations/v1/throws/1/visualisation" => WitseeReply(HttpStatusCode.OK, """
                {"id":111,"bowlingSessionId":101,"calculationsOutputId":1,"throwNumber":1,"values":[
                    {"positionX":0,"positionY":1.5,"positionZ":-1.4},
                    {"positionX":0,"positionY":0.5,"positionZ":-0.9},
                    {"positionX":0,"positionY":0.95,"positionZ":-0.65},
                    {"positionX":0,"positionY":0.18,"positionZ":0},
                    {"positionX":0.01,"positionY":0.1,"positionZ":0.6},
                    {"positionX":0.02,"positionY":0,"positionZ":1.25},
                    {"positionX":0.04,"positionY":0.009,"positionZ":1.8},
                    {"positionX":0.08,"positionY":0,"positionZ":2.35},
                    {"positionX":0.1,"positionZ":2.5},
                    {"positionX":0.13,"positionY":-0.001,"positionZ":7},
                    {"positionX":0.45,"positionY":0.001,"positionZ":18}
                ]}
                """),
            "/api/integrations/v1/throws/3/visualisation" => WitseeReply(HttpStatusCode.OK, """
                {"id":113,"bowlingSessionId":101,"calculationsOutputId":3,"values":[
                    {"positionX":0,"positionY":0,"positionZ":0},
                    {"positionX":1,"positionY":2,"positionZ":3}
                ]}
                """),
            "/api/integrations/v1/throws/2" or "/api/integrations/v1/throws/2/visualisation" or
                "/api/integrations/v1/throws/3" or
                "/api/integrations/v1/bowling-sessions/999" => WitseeReply(HttpStatusCode.NotFound),
            string path when path.StartsWith(ArchiveThrowsPath + "/", StringComparison.Ordinal) => WitseeReply(HttpStatusCode.NotFound),
            _ => throw new InvalidOperationException($"Unexpected Witsee session-card request {request.RequestUri?.AbsolutePath}.")
        };
    }

    private sealed record SessionCardPreview(SessionBallPreview[] Balls, SessionCardStat[] Stats);
    private sealed record SessionBallPreview(string Name, string? PhotoUrl, string? Color);
}
