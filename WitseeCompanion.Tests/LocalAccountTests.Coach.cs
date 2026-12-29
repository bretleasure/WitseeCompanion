using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WitseeCompanion.Web.Data;
using WitseeCompanion.Web.Measurements;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    private const string CoachSource = "coach-archive";
    private const string CoachSettingsPath = "/Settings/Coach";

    [Fact]
    public async Task CoachExportUsesAuthorizedEarlierSessionsAndIndependentContext()
    {
        using var app = new AccountApp(_storage.FullName,
            (_, _) => throw new InvalidOperationException("Coach should read the local archive."));
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        var memberId = await CreateManagedMemberAsync(app);
        using var memberLogin = await SignInAsync(member, "managedMember", "/");
        Assert.Equal("/", GetLocalRedirect(memberLogin));
        await SetCoachEnabledAsync(member, true);
        await SetCoachEnabledAsync(admin, true);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            var owner = await CoachAdminIdAsync(db);
            db.ArchiveSources.AddRange(
                new ArchiveSource { UserId = owner, Id = CoachSource },
                new ArchiveSource { UserId = owner, Id = "other-archive" },
                new ArchiveSource { UserId = memberId, Id = CoachSource });
            db.ArchivedSessions.AddRange(
                CoachSession(owner, 1, "2026-12-01T18:00:00-06:00", Enumerable.Repeat<double?>(300, 40).ToArray()),
                CoachSession(owner, 2, "2026-12-10T18:00:00-06:00", [400, 400]),
                CoachSession(owner, 3, "2026-12-20T18:00:00-06:00", [360, null, 400]),
                CoachSession(owner, 4, "2026-12-25T18:00:00-06:00", [999]),
                CoachSession(owner, 5, "2026-12-21T00:00:00Z", [998]),
                CoachSession(owner, 6, "2026-11-30T18:00:00-06:00", [997]),
                CoachSession(owner, 7, null, [996]),
                CoachSession(owner, 1, "2026-12-12T18:00:00-06:00", [995], "other-archive"),
                CoachSession(memberId, 3, "2026-12-12T18:00:00-06:00", [994]));
            db.BaselineExclusions.AddRange(
                new BaselineExclusion { UserId = owner, SourceId = CoachSource, SessionId = 2 },
                new BaselineExclusion { UserId = owner, SourceId = CoachSource, SessionId = 6 });
            db.MeasurementPreferences.Add(new MeasurementPreference { UserId = owner, UnitSystem = UnitSystem.Metric });
            db.SessionNotes.AddRange(
                new SessionNote { UserId = owner, SourceId = CoachSource, SessionId = 2, Text = "Earlier note" },
                new SessionNote { UserId = owner, SourceId = CoachSource, SessionId = 3, Text = "Practiced a shorter approach." },
                new SessionNote { UserId = owner, SourceId = CoachSource, SessionId = 6, Text = "PRIVATE_OUTSIDE_WINDOW" });
            db.CoachReviews.AddRange(
                CoachFeedback(owner, 6, "## Next Session Goals\nRepeat the drill."),
                CoachFeedback(owner, 3, "PRIVATE_CURRENT_FEEDBACK"),
                CoachFeedback(owner, 4, "PRIVATE_FUTURE_FEEDBACK"),
                CoachFeedback(owner, 5, "PRIVATE_EQUAL_TIME"),
                CoachFeedback(memberId, 3, "PRIVATE_FOREIGN_FEEDBACK"));
            await db.SaveChangesAsync();
        }

        var path = CoachPath(3);
        using var missingSource = await admin.GetAsync("/Sessions/3/Coach");
        using var missingOwner = await member.GetAsync(CoachPath(1));
        Assert.Equal(HttpStatusCode.NotFound, missingSource.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingOwner.StatusCode);

        var inputs = new Dictionary<string, string>
        {
            ["Input.PreviousSessionCount"] = "2",
            ["Input.IncludePreviousNotes"] = "true",
            ["Input.PreviousReviewCount"] = "1",
            ["Input.Goals"] = "PRIVATE_PROFILE",
            ["Input.CustomPrompt"] = "Focus on my release.\r\n## Baseline Review"
        };
        await SaveCoachSettingsAsync(admin, inputs);
        using var response = await admin.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = await response.Content.ReadAsStringAsync();
        var json = CoachTextarea(html, "coach-json");
        var prompt = CoachTextarea(html, "coach-prompt");
        Assert.StartsWith("Focus on my release.\n## Baseline Review", prompt);
        Assert.DoesNotContain("## Session Overview", prompt);
        Assert.Equal(prompt + "\n\n```json\n" + json + "\n```", CoachTextarea(html, "coach-message"));
        Assert.DoesNotContain("PRIVATE_", json);
        Assert.DoesNotContain("PRIVATE_TRAJECTORY", json);

        using var parsed = JsonDocument.Parse(json);
        var export = parsed.RootElement;
        Assert.Equal(1, export.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("km/h", export.GetProperty("metrics").GetProperty("release-speed").GetProperty("unit").GetString());
        var current = export.GetProperty("current");
        Assert.Equal("2026-12-20T18:00:00-06:00", current.GetProperty("date").GetString());
        Assert.Equal("Practiced a shorter approach.", current.GetProperty("notes").GetString());
        var throws = current.GetProperty("throws");
        Assert.Equal(new[] { 1, 3, 5 }, throws.EnumerateArray().Select(item => item.GetProperty("number").GetInt32()));
        Assert.Equal(18, throws[0].GetProperty("release-speed").GetDouble());
        Assert.Equal(0, throws[0].GetProperty("axis-tilt").GetDouble());
        Assert.Equal(JsonValueKind.Null, throws[1].GetProperty("release-rpm").ValueKind);
        Assert.Equal(JsonValueKind.Null, throws[1].GetProperty("ball").ValueKind);
        Assert.Equal("A", throws[0].GetProperty("ball").GetString());
        Assert.Equal(1, current.GetProperty("balls").GetProperty("B").GetProperty("throwCount").GetInt32());
        Assert.Equal("Practice ball", current.GetProperty("balls").GetProperty("A").GetProperty("name").GetString());
        Assert.Equal("Spare ball", current.GetProperty("balls").GetProperty("B").GetProperty("name").GetString());

        var stats = current.GetProperty("stats").GetProperty("release-rpm");
        Assert.Equal(2, stats.GetProperty("n").GetInt32());
        Assert.Equal(380, stats.GetProperty("mean").GetDouble());
        Assert.Equal(20, stats.GetProperty("sd").GetDouble());
        Assert.Equal(360, current.GetProperty("firstThird").GetProperty("release-rpm").GetProperty("mean").GetDouble());
        Assert.Equal(400, current.GetProperty("lastThird").GetProperty("release-rpm").GetProperty("mean").GetDouble());
        var history = export.GetProperty("history");
        Assert.Equal(2, history.GetArrayLength());
        Assert.Equal(40, history[0].GetProperty("stats").GetProperty("release-rpm").GetProperty("n").GetInt32());
        Assert.Equal("Earlier note", history[1].GetProperty("notes").GetString());
        var recent = export.GetProperty("recent").GetProperty("release-rpm");
        Assert.Equal(350, recent.GetProperty("mean").GetDouble());
        Assert.Equal(30, recent.GetProperty("delta").GetDouble());
        var baseline = export.GetProperty("baseline");
        Assert.Equal(1, baseline.GetProperty("sessionCount").GetInt32());
        Assert.Equal(80, baseline.GetProperty("stats").GetProperty("release-rpm").GetProperty("delta").GetDouble());
        Assert.Equal("## Next Session Goals\nRepeat the drill.",
            Assert.Single(export.GetProperty("previousFeedback").EnumerateArray()).GetProperty("markdown").GetString());

        inputs["Input.IncludeCurrentNotes"] = "false";
        inputs["Input.IncludePreviousNotes"] = "false";
        inputs["Input.IncludePreviousFeedback"] = "false";
        inputs["Input.CompareBalls"] = "false";
        inputs["Input.SummariesOnly"] = "true";
        await SaveCoachSettingsAsync(admin, inputs);
        var reducedHtml = await admin.GetStringAsync(path);
        var reduced = CoachTextarea(reducedHtml, "coach-json");
        Assert.DoesNotContain("Practiced a shorter approach.", reducedHtml);
        Assert.DoesNotContain("Earlier note", reducedHtml);
        Assert.DoesNotContain("Repeat the drill.", reducedHtml);
        Assert.DoesNotContain("\"previousFeedback\"", reduced);
        Assert.DoesNotContain("\"throws\"", reduced);
        Assert.DoesNotContain("\"balls\"", reduced);
        Assert.Contains("\"baseline\"", reduced);
    }

    [Fact]
    public async Task CoachIsOptInAndUsesPrivateSettingsAcrossSignIn()
    {
        using var app = new AccountApp(_storage.FullName);
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        await CreateManagedMemberAsync(app);
        using var memberLogin = await SignInAsync(member, "managedMember", "/");
        Assert.Equal("/", GetLocalRedirect(memberLogin));
        await SeedCoachSessionAsync(app);

        var path = CoachPath(1);
        var details = $"/Sessions/1?sourceId={CoachSource}";
        var disabledSettings = await member.GetStringAsync(SettingsPath);
        Assert.Contains("Enable AI Coach on my sessions", disabledSettings);
        Assert.DoesNotContain("Manage AI Coach defaults", disabledSettings);
        Assert.DoesNotContain("Save Coach setting", disabledSettings);
        Assert.DoesNotContain("Enable AI Coach on my sessions", await member.GetStringAsync(CoachSettingsPath));
        await SaveCoachSettingsAsync(member, new() { ["Input.Enabled"] = "true" });
        Assert.DoesNotContain("id=\"coach\"", await member.GetStringAsync(details));
        using var disabled = await member.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
        using var disabledMessage = await member.GetAsync(path + "&handler=Message");
        Assert.Equal(HttpStatusCode.NotFound, disabledMessage.StatusCode);
        using var disabledEditor = await member.GetAsync($"/Sessions/1/Coach/Text?sourceId={CoachSource}&handler=Notes");
        Assert.Equal(HttpStatusCode.NotFound, disabledEditor.StatusCode);

        await SetCoachEnabledAsync(member, true);
        var enabledSettings = await member.GetStringAsync(SettingsPath);
        Assert.Matches("<input(?=[^>]*name=\"CoachEnabled\")(?=[^>]*checked=\"checked\")[^>]*>", enabledSettings);
        Assert.Contains("Manage AI Coach defaults", enabledSettings);
        Assert.DoesNotContain("Manage AI Connections", enabledSettings);
        Assert.Contains("Coaching method", enabledSettings);
        Assert.DoesNotContain("Preferred AI chat", enabledSettings);
        Assert.Matches("""<form(?=[^>]*handler=SaveCoachUsage)(?=[^>]*data-coach-autosave)[^>]*>""", enabledSettings);
        var defaults = await member.GetStringAsync(CoachSettingsPath);
        Assert.DoesNotContain("Coaching method", defaults);
        Assert.Contains("Save defaults", defaults);
        var editablePrompt = CoachTextarea(defaults, "Input_CustomPrompt");
        Assert.Contains("## Recommended Practice", editablePrompt);
        Assert.Contains("## Next Session Goals", editablePrompt);
        Assert.DoesNotContain("Save Coach setting", enabledSettings);
        var visible = await member.GetStringAsync(details);
        Assert.Contains("id=\"coach\"", visible);
        Assert.Contains("Get AI analysis", visible);
        Assert.DoesNotContain("Preview review", visible);
        Assert.Contains("data-coach-message-url=", visible);
        Assert.Contains("id=\"throws\"", visible);
        Assert.True(visible.IndexOf("id=\"throws\"", StringComparison.Ordinal) < visible.IndexOf("id=\"coach\"", StringComparison.Ordinal));
        Assert.Matches("""<h2 id="coach-heading">AI Coach</h2>\s*<h3 id="coach-personal-notes">Personal notes</h3>""", visible);
        var firstPage = await member.GetStringAsync(path);
        var firstPrompt = CoachTextarea(firstPage, "coach-prompt");
        Assert.Contains("Act as a bowling coach.", firstPrompt);
        Assert.Contains("Omit sample-size notation", firstPrompt);
        Assert.Contains("Leave out the prompt, the input JSON and raw throw-by-throw data", firstPrompt);
        Assert.DoesNotContain("Review instructions", firstPage);
        using var firstExport = JsonDocument.Parse(CoachTextarea(firstPage, "coach-json"));
        Assert.False(firstExport.RootElement.TryGetProperty("history", out _));
        Assert.Equal("Practice ball", firstExport.RootElement.GetProperty("current").GetProperty("balls")
            .GetProperty("A").GetProperty("name").GetString());
        var changes = new Dictionary<string, string>
        {
            ["Input.Handedness"] = "Right-handed",
            ["Input.DeliveryStyle"] = "Tweener",
            ["Input.Goals"] = "MY_PRIVATE_PRACTICE_GOAL",
            ["Input.CustomPrompt"] = "Assess consistency."
        };

        using var missingToken = await member.PostAsync(CoachSettingsPath + "?handler=Save", new FormUrlEncodedContent(changes));
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);
        changes["Input.PreviousSessionCount"] = "21";
        using var invalid = await PostCoachAsync(member, CoachSettingsPath, "Save", changes);
        Assert.Contains("between 0 and 20", await invalid.Content.ReadAsStringAsync());
        Assert.Equal(firstPrompt, CoachTextarea(await member.GetStringAsync(path), "coach-prompt"));

        changes["Input.PreviousSessionCount"] = "2";
        await SaveCoachSettingsAsync(member, changes);
        var customPrompt = CoachTextarea(await member.GetStringAsync(path), "coach-prompt");
        Assert.StartsWith("Assess consistency.", customPrompt);
        await SetCoachEnabledAsync(member, false);
        using var hidden = await member.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        await SetCoachEnabledAsync(member, true);
        Assert.Equal(customPrompt, CoachTextarea(await member.GetStringAsync(path), "coach-prompt"));
        changes["Input.CustomPrompt"] = customPrompt;
        await SaveCoachSettingsAsync(member, changes);
        using var signedOut = await member.PostAsync("/Account/Logout", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = await ReadFormTokenAsync(member, path) }));
        Assert.Equal(HttpStatusCode.Redirect, signedOut.StatusCode);
        using var signedIn = await SignInAsync(member, "managedMember", path);
        Assert.Equal(path, GetLocalRedirect(signedIn));
        var retained = await member.GetStringAsync(path);
        Assert.Equal(customPrompt, CoachTextarea(retained, "coach-prompt"));
        Assert.DoesNotContain("MY_PRIVATE_PRACTICE_GOAL", CoachTextarea(retained, "coach-json"));
        using var copied = await member.GetAsync(path + "&handler=Message");
        Assert.True(copied.Headers.CacheControl?.NoStore);
        using var clipboard = JsonDocument.Parse(await copied.Content.ReadAsStringAsync());
        Assert.Equal(CoachTextarea(retained, "coach-message"), clipboard.RootElement.GetProperty("message").GetString());
        Assert.Equal("message", Assert.Single(clipboard.RootElement.EnumerateObject()).Name);
        Assert.DoesNotContain("MY_PRIVATE_PRACTICE_GOAL", await admin.GetStringAsync(CoachSettingsPath));

        changes["Input.IncludeProfile"] = "true";
        using var restored = await PostCoachAsync(member, CoachSettingsPath, "RestorePrompt", changes);
        Assert.Contains("Act as a bowling coach.", await restored.Content.ReadAsStringAsync());
        Assert.Equal(customPrompt, CoachTextarea(await member.GetStringAsync(path), "coach-prompt"));
        changes.Remove("Input.CustomPrompt");
        await SaveCoachSettingsAsync(member, changes);
        var profileReview = await member.GetStringAsync(path);
        Assert.Equal(firstPrompt, CoachTextarea(profileReview, "coach-prompt"));
        using var profileExport = JsonDocument.Parse(CoachTextarea(profileReview, "coach-json"));
        var profile = profileExport.RootElement.GetProperty("profile");
        Assert.Equal("Tweener", profile.GetProperty("deliveryStyle").GetString());
        Assert.Equal("Right-handed", profile.GetProperty("handedness").GetString());
        Assert.Equal("MY_PRIVATE_PRACTICE_GOAL", profile.GetProperty("goals").GetString());
    }

    [Fact]
    public async Task CoachTextEditsAreIndependentSafeAndRejectStaleWrites()
    {
        using var app = new AccountApp(_storage.FullName);
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        await CreateManagedMemberAsync(app);
        using var memberLogin = await SignInAsync(member, "managedMember", "/");
        Assert.Equal("/", GetLocalRedirect(memberLogin));
        await SeedCoachSessionAsync(app, "localAdmin");
        await SetCoachEnabledAsync(admin, true);
        await SetCoachEnabledAsync(member, true);
        var details = $"/Sessions/1?sourceId={CoachSource}";
        var editor = $"/Sessions/1/Coach/Text?sourceId={CoachSource}";
        var note = new Dictionary<string, string> { ["noteText"] = "My <observations>\r\nShorter approach." };
        Assert.Contains("handler=SaveCoachNotes", await admin.GetStringAsync(details));
        using var invalidNote = await PostCoachAsync(admin, details, "SaveCoachNotes", new() { ["noteText"] = " " });
        var noteErrors = await invalidNote.Content.ReadAsStringAsync();
        Assert.Contains("Enter personal notes.", noteErrors);
        Assert.Contains("id=\"coach-notes-editor\"", noteErrors);
        Assert.Contains("data-coach-cancel", noteErrors);
        using var savedNote = await PostCoachAsync(admin, details, "SaveCoachNotes", note);
        Assert.Equal(details, GetLocalRedirect(savedNote));

        var markdown = """
            ## Unexpected heading
            - **Steady**
            <script>bad()</script>
            ![image](https://external.example/p.png)

            Comparing the first five throws with the last five:

            | Metric | First third | Last third | Observed direction |
            |---|---:|---:|---|
            | Release speed | 22.06 mph | 21.93 mph | **Essentially unchanged** |
            | Release RPM | 217.55 rpm | 196.69 rpm | Lower \| <b>use caution</b> |

            The speed barely moved.
            """.ReplaceLineEndings("\n");
        var feedback = new Dictionary<string, string> { ["Text"] = markdown, ["Provider"] = "Example chat" };
        using var preview = await PostCoachAsync(admin, editor, "PreviewPastedFeedback", feedback, "PasteFeedback");
        var previewHtml = await preview.Content.ReadAsStringAsync();
        AssertCoachMarkdown(previewHtml);
        Assert.DoesNotContain("name=\"Provider\"", previewHtml);
        Assert.Contains("No AI Coach feedback saved.", await admin.GetStringAsync(details));

        using var savedFeedback = await PostCoachAsync(admin, editor, "SavePastedFeedback", feedback, "PasteFeedback");
        Assert.Equal(details, GetLocalRedirect(savedFeedback));
        var session = await admin.GetStringAsync(details);
        AssertCoachMarkdown(session);
        Assert.Contains("Pasted", session);
        Assert.DoesNotContain("Example chat", session);
        Assert.Contains("My &lt;observations&gt;", session);
        using var conflictingNote = await PostCoachAsync(admin, details, "SaveCoachNotes",
            new() { ["noteText"] = "Keep this draft." });
        Assert.Equal(HttpStatusCode.Conflict, conflictingNote.StatusCode);
        var conflict = await conflictingNote.Content.ReadAsStringAsync();
        Assert.Contains("The saved notes changed.", conflict);
        Assert.Contains("Keep this draft.", CoachTextarea(conflict, "coach-note-text"));
        var original = await admin.GetStringAsync(CoachPath(1) + "&handler=OriginalFeedback");
        Assert.Equal(markdown, CoachTextarea(original, "coach-original").TrimStart('\n'));

        var edit = await admin.GetStringAsync(details + "&edit=feedback");
        Assert.Contains("data-coach-editor-form", edit);
        Assert.Contains("Save feedback", edit);
        var feedbackVersion = CoachHiddenValue(edit, "feedbackVersion");
        Assert.True(Guid.TryParse(feedbackVersion, out _));
        using var noConfirmation = await PostCoachAsync(admin, editor, "SavePastedFeedback",
            new() { ["Version"] = feedbackVersion, ["Text"] = "Unconfirmed replacement." }, "PasteFeedback");
        Assert.Contains("Confirm that you want to replace", await noConfirmation.Content.ReadAsStringAsync());
        var feedbackEdit = new Dictionary<string, string> { ["feedbackVersion"] = feedbackVersion, ["feedbackText"] = "Plain text feedback." };
        using var savedEdit = await PostCoachAsync(admin, details, "SaveCoachFeedback", feedbackEdit);
        Assert.Equal(details, GetLocalRedirect(savedEdit));
        feedbackEdit["feedbackText"] = "Keep this feedback draft.";
        using var staleEdit = await PostCoachAsync(admin, details, "SaveCoachFeedback", feedbackEdit);
        Assert.Equal(HttpStatusCode.Conflict, staleEdit.StatusCode);
        Assert.Contains("Keep this feedback draft.", CoachTextarea(await staleEdit.Content.ReadAsStringAsync(), "coach-feedback-text"));

        var deleteNotes = await admin.GetStringAsync(editor + "&handler=ConfirmDeleteNotes");
        var noteVersion = Regex.Match(deleteNotes, "name=\"Version\" value=\"([^\"]+)\"").Groups[1].Value;
        using var unauthorized = await PostCoachAsync(member, editor, "DeleteNotes",
            new() { ["Version"] = noteVersion, ["Confirm"] = "true" }, tokenPath: "/");
        Assert.Equal(HttpStatusCode.NotFound, unauthorized.StatusCode);
        using var deletedNote = await PostCoachAsync(admin, editor, "DeleteNotes",
            new() { ["Version"] = noteVersion, ["Confirm"] = "true" }, "ConfirmDeleteNotes");
        Assert.Equal(details, GetLocalRedirect(deletedNote));
        using var duplicate = await PostCoachAsync(admin, editor, "SavePastedFeedback", new() { ["Text"] = "Duplicate" }, "PasteFeedback");
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        session = await admin.GetStringAsync(details);
        Assert.Contains("No personal notes saved.", session);
        Assert.Contains("Plain text feedback.", session);
        await SetCoachEnabledAsync(admin, false);
        Assert.DoesNotContain("Plain text feedback.", await admin.GetStringAsync(details));
        using var hiddenOriginal = await admin.GetAsync(CoachPath(1) + "&handler=OriginalFeedback");
        Assert.Equal(HttpStatusCode.NotFound, hiddenOriginal.StatusCode);
        await SetCoachEnabledAsync(admin, true);
        Assert.Contains("Plain text feedback.", await admin.GetStringAsync(details));

        using var secondNote = await PostCoachAsync(admin, details, "SaveCoachNotes", note);
        Assert.Equal(details, GetLocalRedirect(secondNote));
        var throwDeletePath = $"/Sessions/1/Delete/1?sourceId={CoachSource}";
        using var deletedThrow = await PostArchiveDeletionAsync(admin, throwDeletePath, await ReadFormTokenAsync(admin, throwDeletePath));
        Assert.Equal(details, GetLocalRedirect(deletedThrow));
        session = await admin.GetStringAsync(details);
        Assert.Contains("My &lt;observations&gt;", session);
        Assert.Contains("Plain text feedback.", session);

        var sessionDeletePath = $"/Sessions/1/Delete?sourceId={CoachSource}";
        using var deletedSession = await PostArchiveDeletionAsync(admin, sessionDeletePath, await ReadFormTokenAsync(admin, sessionDeletePath));
        Assert.Equal("/", GetLocalRedirect(deletedSession));
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        Assert.False(await db.SessionNotes.AnyAsync());
        Assert.False(await db.CoachReviews.AnyAsync());
    }

    private static string CoachPath(long id) => $"/Sessions/{id}/Coach?sourceId={CoachSource}";

    private static Task<string> CoachAdminIdAsync(CompanionDbContext db) =>
        db.Users.Where(user => user.UserName == "localAdmin").Select(user => user.Id).SingleAsync();

    private static async Task SeedCoachSessionAsync(AccountApp app, string userName = "managedMember")
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var owner = await db.Users.Where(user => user.UserName == userName).Select(user => user.Id).SingleAsync();
        db.ArchiveSources.Add(new ArchiveSource { UserId = owner, Id = CoachSource });
        db.ArchivedSessions.Add(CoachSession(owner, 1, "2026-12-01T18:00:00-06:00", [300]));
        await db.SaveChangesAsync();
    }

    private static ArchivedSession CoachSession(string owner, long id, string? date, double?[] rpm, string source = CoachSource)
    {
        var json = JsonSerializer.Serialize(new { id, name = "Practice", createdAt = date });
        var session = new ArchivedSession
        {
            UserId = owner, SourceId = source, SessionId = id, DiscoveryJson = json, SessionJson = json,
            HasDetails = true, ThrowsComplete = true
        };
        for (var index = rpm.Length - 1; index >= 0; index--)
        {
            var itemId = index + 1;
            session.Throws.Add(new ArchivedThrow
            {
                UserId = owner, SourceId = source, SessionId = id, ThrowId = itemId,
                SummaryJson = JsonSerializer.Serialize(new { id = itemId, throwNumber = 2 * index + 1, releaseRpm = rpm[index] }),
                CalculationJson = index == 1 ? null : JsonSerializer.Serialize(new
                {
                    ballReleaseSpeedMs = 5, axisTilt = 0, userBallId = itemId == 3 ? (int?)null : itemId,
                    userBallName = itemId == 3 ? "Spare ball" : "Practice ball"
                }),
                VisualizationJson = """{"test":"PRIVATE_TRAJECTORY"}""",
                CalculationIncomplete = false
            });
        }

        return session;
    }

    private static CoachReview CoachFeedback(string owner, long id, string text) =>
        new() { UserId = owner, SourceId = CoachSource, SessionId = id, Markdown = text, Version = Guid.NewGuid() };

    private static async Task SetCoachEnabledAsync(HttpClient client, bool enabled)
    {
        using var saved = await PostCoachAsync(client, SettingsPath, "SaveCoach",
            new() { ["CoachEnabled"] = enabled ? "true" : "false" });
        Assert.Equal(SettingsPath, GetLocalRedirect(saved));
    }

    private static async Task SaveCoachSettingsAsync(HttpClient client, Dictionary<string, string> fields)
    {
        using var saved = await PostCoachAsync(client, CoachSettingsPath, "Save", fields);
        Assert.Equal(CoachSettingsPath, GetLocalRedirect(saved));
    }

    private static async Task<HttpResponseMessage> PostCoachAsync(HttpClient client, string path, string handler,
        Dictionary<string, string> fields, string? getHandler = null, string? tokenPath = null,
        Action<HttpRequestMessage>? configure = null)
    {
        var separator = path.Contains('?') ? "&" : "?";
        var form = new Dictionary<string, string>(fields)
        {
            ["__RequestVerificationToken"] = await ReadFormTokenAsync(client,
                tokenPath ?? (getHandler is null ? path : path + separator + "handler=" + getHandler))
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, path + separator + "handler=" + handler)
        {
            Content = new FormUrlEncodedContent(form)
        };
        configure?.Invoke(request);
        return await client.SendAsync(request);
    }

    private static string CoachTextarea(string html, string id)
    {
        var match = Regex.Match(html, $"""<textarea\b[^>]*\sid="{Regex.Escape(id)}"[^>]*>(.*?)</textarea>""", RegexOptions.Singleline);
        Assert.True(match.Success, $"The {id} textarea was missing.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static void AssertCoachMarkdown(string html)
    {
        Assert.Contains("<h4>Unexpected heading</h4>", html);
        Assert.Contains("<strong>Steady</strong>", html);
        Assert.Contains("&lt;script&gt;bad()&lt;/script&gt;", html);
        Assert.DoesNotContain("<script>bad()", html);
        Assert.DoesNotContain("src=\"https://external.example", html);
        Assert.Contains("<table><thead><tr><th scope=\"col\">Metric</th>", html);
        Assert.Contains("<th class=\"coach-align-end\" scope=\"col\">First third</th>", html);
        Assert.Contains("<td class=\"coach-align-end\">22.06 mph</td>", html);
        Assert.Contains("<td><strong>Essentially unchanged</strong></td>", html);
        Assert.Contains("<td>Lower | &lt;b&gt;use caution&lt;/b&gt;</td>", html);
        Assert.Contains("</tbody></table></div><p>The speed barely moved.</p>", html);
    }
}
