using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WitseeCompanion.Web.Data;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    private const string AiConnectionsPath = "/Settings/AiConnections";
    private const string PersonalAiProvidersPath = "/Settings/AiProviders";
    private const string GlobalAiProvidersPath = "/Admin/AiProviders";

    [Fact]
    public async Task CoachProviderCatalogSharesGlobalEntriesAndKeepsPersonalEntriesPrivate()
    {
        var personalTests = 0;
        using var app = new AccountApp(_storage.FullName, configure: builder => builder.ConfigureServices(services =>
            services.AddHttpClient("CoachPersonalProvider").ConfigurePrimaryHttpMessageHandler(() => new CoachTestTransport(
                (request, _) =>
                {
                    personalTests++;
                    Assert.Equal("https://personal.example/v1/models", request.RequestUri!.AbsoluteUri);
                    Assert.Equal("personal-test-key", request.Headers.Authorization?.Parameter);
                    return Task.FromResult(CoachProviderJson("""{"data":[{"id":"vendor/personal-model"}]}"""));
                }))));
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        await CreateManagedMemberAsync(app);
        using var memberLogin = await SignInAsync(member, "managedMember", "/");
        Assert.Equal("/", GetLocalRedirect(memberLogin));
        await SetCoachEnabledAsync(member, true);

        using var denied = await member.GetAsync(GlobalAiProvidersPath);
        Assert.StartsWith("/Account/AccessDenied", GetLocalRedirect(denied));
        var adminPage = await admin.GetStringAsync("/Admin");
        Assert.Contains("Global AI Providers", adminPage);
        Assert.Contains($"href=\"{GlobalAiProvidersPath}\"", adminPage);

        var globalFields = CoachProviderFields("Shared Hermes", "http://127.0.0.1:8642/p/coach/v1", "hermes-agent");
        globalFields["Input.Kind"] = "Hermes";
        globalFields["Input.AllowAnonymous"] = "true";
        using var savedGlobal = await PostCoachAsync(admin, GlobalAiProvidersPath, "Save", globalFields);
        Assert.Equal(GlobalAiProvidersPath, GetLocalRedirect(savedGlobal));
        var cards = await admin.GetStringAsync(GlobalAiProvidersPath);
        Assert.Contains("coach-provider-card", cards);
        Assert.Contains("aria-label=\"Edit Shared Hermes\"", cards);
        Assert.Contains("aria-label=\"Delete Shared Hermes\"", cards);
        Assert.DoesNotContain("Hermes defaults", cards);
        Assert.DoesNotContain("default Gemini URL", cards);

        using var blocked = await PostCoachAsync(member, PersonalAiProvidersPath, "Save",
            CoachProviderFields("Private address", "https://192.168.1.20/v1", "test-model"));
        Assert.Contains("Enter a public HTTPS provider base URL", await blocked.Content.ReadAsStringAsync());

        var personalFields = CoachProviderFields("Member provider", "https://personal.example/v1", "vendor/personal-model");
        using var savedPersonal = await PostCoachAsync(member, PersonalAiProvidersPath, "Save", personalFields);
        Assert.Equal(PersonalAiProvidersPath, GetLocalRedirect(savedPersonal));

        var adminChoices = await admin.GetStringAsync(AiConnectionsPath);
        Assert.Contains("Shared Hermes", adminChoices);
        Assert.DoesNotContain("Member provider", adminChoices);
        var memberChoices = await member.GetStringAsync(AiConnectionsPath);
        Assert.Contains("Shared Hermes", memberChoices);
        Assert.Contains("Member provider", memberChoices);
        Assert.Contains($"href=\"{PersonalAiProvidersPath}\"", memberChoices);

        Guid personalId;
        Guid personalVersion;
        CoachProviderDefinition global;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            global = await db.CoachProviderDefinitions.SingleAsync(item => item.UserId == null);
            var personal = await db.CoachProviderDefinitions.SingleAsync(item => item.UserId != null);
            personalId = personal.Id;
            personalVersion = personal.Version;
        }

        var oldChoice = CoachChoice(memberChoices, $"ui:{global.Id:N}/hermes-agent");
        globalFields["Input.Version"] = global.Version.ToString();
        globalFields["Input.BaseUrl"] = "https://changed.example/v1";
        using var moved = await PostCoachAsync(admin, $"{GlobalAiProvidersPath}?id={global.Id}", "Save", globalFields);
        Assert.Equal(GlobalAiProvidersPath, GetLocalRedirect(moved));
        using var staleChoice = await PostCoachAsync(member, AiConnectionsPath, "Save",
            new() { ["destination"] = oldChoice, ["credential"] = "old-provider-key" });
        Assert.Contains("The provider may have changed", await staleChoice.Content.ReadAsStringAsync());

        using var hidden = await admin.GetAsync(PersonalAiProvidersPath + $"?id={personalId}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        var personalChoice = CoachChoice(memberChoices, $"ui:{personalId:N}/vendor/personal-model");
        using var forged = await PostCoachAsync(admin, AiConnectionsPath, "Save",
            new() { ["destination"] = personalChoice, ["credential"] = "test-key" });
        Assert.Contains("Choose an approved destination", await forged.Content.ReadAsStringAsync());

        using var start = await PostCoachAsync(member, SettingsPath, "SaveCoachUsage", new() { ["connected"] = "true" });
        var setupPath = GetLocalRedirect(start);
        Assert.StartsWith(AiConnectionsPath + "?activate=", setupPath);
        Assert.Contains("Save a connection to start using Connected AI.", await member.GetStringAsync(setupPath));
        using var previousRoute = await member.GetAsync("/Settings/CoachConnections");
        Assert.Equal(HttpStatusCode.NotFound, previousRoute.StatusCode);
        var version = await SaveCoachConnectionAsync(member, $"ui:{personalId:N}/vendor/personal-model", "personal-test-key",
            activate: true);
        Assert.Contains("Manage AI Connections", await member.GetStringAsync(SettingsPath));
        using var test = await PostCoachAsync(member, AiConnectionsPath, "Test", new() { ["version"] = version });
        Assert.Equal(AiConnectionsPath, GetLocalRedirect(test));
        Assert.Equal(1, personalTests);

        personalFields["Input.Version"] = personalVersion.ToString();
        personalFields["Input.Models"] = "new-model";
        var editPath = $"{PersonalAiProvidersPath}?id={personalId}";
        using var edit = await PostCoachAsync(member, editPath, "Save", personalFields);
        Assert.Equal(PersonalAiProvidersPath, GetLocalRedirect(edit));
        var settings = await member.GetStringAsync(SettingsPath);
        Assert.Contains("new-model", await member.GetStringAsync(AiConnectionsPath));
        Assert.Contains("value=\"false\" selected=\"selected\">Copy and paste", settings);

        Guid currentVersion;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            currentVersion = await db.CoachProviderDefinitions.Where(item => item.Id == personalId)
                .Select(item => item.Version).SingleAsync();
        }

        var confirmation = await member.GetStringAsync($"{PersonalAiProvidersPath}?handler=ConfirmDelete&id={personalId}");
        Assert.Contains("Delete Member provider?", confirmation);
        Assert.Contains("Member provider", await member.GetStringAsync(AiConnectionsPath));
        using var deleted = await PostCoachAsync(member, editPath, "Delete",
            new() { ["version"] = currentVersion.ToString(), ["confirm"] = "true" });
        Assert.Equal(PersonalAiProvidersPath, GetLocalRedirect(deleted));
        Assert.DoesNotContain("Member provider", await member.GetStringAsync(AiConnectionsPath));
        Assert.Contains("Shared Hermes", await member.GetStringAsync(AiConnectionsPath));
        await using var finalScope = app.Services.CreateAsyncScope();
        var finalDatabase = finalScope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        Assert.False(await finalDatabase.CoachConnections.AnyAsync());
    }

    private static Dictionary<string, string> CoachProviderFields(string label, string url, string model) => new()
    {
        ["Input.Label"] = label, ["Input.Kind"] = "OpenAICompatible", ["Input.BaseUrl"] = url, ["Input.Models"] = model
    };

    [Fact]
    public async Task ConnectedCoachAnalyzesFromSessionAndPreservesNewerFeedback()
    {
        var calls = new List<(HttpMethod Method, string Url, string? Credential, string? Body)>();
        var redirect = false;
        Action? beforeSend = null;
        Func<Task>? duringReview = null;
        using var app = new AccountApp(_storage.FullName, configure: builder => builder.ConfigureServices(services =>
            services.AddHttpClient("CoachProvider", _ => beforeSend?.Invoke())
                .ConfigurePrimaryHttpMessageHandler(() => new CoachTestTransport(
                async (request, cancellationToken) =>
                {
                    calls.Add((request.Method, request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.Parameter,
                        request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
                    if (request.Method == HttpMethod.Get)
                    {
                        return CoachProviderJson("""{"data":[{"id":"hermes-agent"}]}""");
                    }

                    if (redirect)
                    {
                        return new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://other.example/") } };
                    }

                    if (duringReview is not null)
                    {
                        await duringReview();
                    }

                    return CoachProviderJson("""
                        {"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"## Strengths\nSteady speed","reasoning_content":"private reasoning"}}]}
                        """);
                }))), hostSettings: new Dictionary<string, string?>
        {
            ["Coach:Endpoints:hermes:Kind"] = "Hermes",
            ["Coach:Endpoints:hermes:BaseUrl"] = "https://hermes.example/p/coach/v1",
            ["Coach:Endpoints:other:BaseUrl"] = "https://other.example/v1",
            ["Coach:Endpoints:other:Models:0"] = "other-model",
            ["Coach:Endpoints:rejected:BaseUrl"] = "http://unapproved.example/v1",
            ["Coach:Endpoints:rejected:Models:0"] = "rejected-model"
        });
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        await CreateManagedMemberAsync(app);
        using var memberLogin = await SignInAsync(member, "managedMember", "/");
        Assert.Equal("/", GetLocalRedirect(memberLogin));
        await SetCoachEnabledAsync(member, true);
        await SeedCoachSessionAsync(app);

        using var invalid = await PostCoachAsync(member, AiConnectionsPath, "Save",
            new() { ["destination"] = "rejected/rejected-model", ["credential"] = "invalid-credential" });
        Assert.Contains("Choose an approved destination", await invalid.Content.ReadAsStringAsync());
        Assert.Empty(calls);

        var adminVersion = await SaveCoachConnectionAsync(admin, "hermes/hermes-agent", "test-admin-key");
        var version = await SaveCoachConnectionAsync(member, "hermes/hermes-agent", "test-member-key");
        using var adminTest = await PostCoachAsync(admin, AiConnectionsPath, "Test", new() { ["version"] = adminVersion });
        using var memberTest = await PostCoachAsync(member, AiConnectionsPath, "Test", new() { ["version"] = version },
            configure: request => request.Headers.Accept.ParseAdd("application/json"));
        Assert.Equal(AiConnectionsPath, GetLocalRedirect(adminTest));
        Assert.Contains("Connection verified.", await admin.GetStringAsync(AiConnectionsPath));
        Assert.Equal(HttpStatusCode.OK, memberTest.StatusCode);
        using var testResult = JsonDocument.Parse(await memberTest.Content.ReadAsStringAsync());
        Assert.True(testResult.RootElement.GetProperty("passed").GetBoolean());
        Assert.Contains("Connection verified.", testResult.RootElement.GetProperty("message").GetString());
        Assert.Equal("test-admin-key", calls[0].Credential);
        Assert.Equal("test-member-key", calls[1].Credential);
        Assert.All(calls, call =>
        {
            Assert.Equal(HttpMethod.Get, call.Method);
            Assert.Equal("https://hermes.example/p/coach/v1/models", call.Url);
            Assert.Null(call.Body);
        });
        var connectionPage = await member.GetStringAsync(AiConnectionsPath);
        Assert.Contains("API key saved. Enter a new key to replace it.", connectionPage);
        Assert.Matches("""<input[^>]*id="coach-credential"[^>]*placeholder="[^"]+"[^>]*/?>""", connectionPage);
        Assert.DoesNotContain("test-member-key", connectionPage);

        var path = CoachPath(1);
        var details = $"/Sessions/1?sourceId={CoachSource}";
        Assert.Contains("Paste feedback", await member.GetStringAsync(details));
        await SaveCoachSettingsAsync(member, new() { ["Input.CustomPrompt"] = "Focus on consistency." });
        var expectedMessage = CoachTextarea(await member.GetStringAsync(path), "coach-message");
        using var preferredChat = await PostCoachAsync(member, SettingsPath, "SaveCoachUsage", new()
        {
            ["connectionVersion"] = version, ["connected"] = "false", ["preferredChat"] = "Gemini"
        });
        Assert.Equal(SettingsPath, GetLocalRedirect(preferredChat));
        await SetConnectedCoachMethodAsync(member, version);
        var sessionPage = await member.GetStringAsync(details);
        Assert.Contains("handler=GenerateCoach", sessionPage);
        Assert.DoesNotContain("Paste feedback", sessionPage);
        Assert.DoesNotContain("data-coach-message-url", sessionPage);
        Assert.DoesNotContain("Preferred AI chat", await member.GetStringAsync(SettingsPath));
        using var preview = await member.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, preview.StatusCode);
        Assert.Equal(2, calls.Count);

        using var stale = await PostCoachAsync(member, details, "GenerateCoach",
            new() { ["connectionVersion"] = Guid.NewGuid().ToString() });
        Assert.Contains("connection is unavailable or has changed",
            await member.GetStringAsync(GetLocalRedirect(stale)));
        Assert.Equal(2, calls.Count);
        var requestFields = new Dictionary<string, string>
        {
            ["connectionVersion"] = CoachHiddenValue(sessionPage, "connectionVersion")
        };

        // Change the saved sharing selection after preparation, before the request reaches the transport.
        beforeSend = () =>
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            db.CoachPreferences.Where(item => item.Enabled)
                .ExecuteUpdate(update => update.SetProperty(item => item.SummariesOnly, true));
        };
        using var changedSharing = await PostCoachAsync(member, details, "GenerateCoach", requestFields);
        Assert.Contains("Nothing was sent", await member.GetStringAsync(GetLocalRedirect(changedSharing)));
        Assert.Equal(2, calls.Count);
        beforeSend = () =>
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            var activeVersion = Guid.Parse(requestFields["connectionVersion"]);
            Assert.Equal(1, db.CoachConnections.Where(item => item.Version == activeVersion).ExecuteDelete());
        };
        using var revoked = await PostCoachAsync(member, details, "GenerateCoach", requestFields);
        Assert.Contains("Nothing was sent", await member.GetStringAsync(GetLocalRedirect(revoked)));
        Assert.Equal(2, calls.Count);
        beforeSend = null;
        requestFields["connectionVersion"] = await SaveCoachConnectionAsync(member, "hermes/hermes-agent",
            "test-member-key", activate: true);
        await SaveCoachSettingsAsync(member, new() { ["Input.CustomPrompt"] = "Focus on consistency." });

        redirect = true;
        using var refused = await PostCoachAsync(member, details, "GenerateCoach", requestFields);
        var failedPage = await member.GetStringAsync(GetLocalRedirect(refused));
        Assert.Contains("tried to redirect", failedPage);
        Assert.Contains("No AI Coach feedback saved.", failedPage);
        var sent = Assert.Single(calls.Skip(2));
        Assert.Equal("https://hermes.example/p/coach/v1/chat/completions", sent.Url);
        Assert.Equal("test-member-key", sent.Credential);
        using var sentRequest = JsonDocument.Parse(sent.Body!);
        var payload = sentRequest.RootElement;
        Assert.Equal("hermes-agent", payload.GetProperty("model").GetString());
        Assert.False(payload.GetProperty("stream").GetBoolean());
        Assert.Equal(expectedMessage, payload.GetProperty("messages")[0].GetProperty("content").GetString());

        redirect = false;
        duringReview = async () =>
        {
            using var duplicate = await PostCoachAsync(member, details, "GenerateCoach", requestFields);
            Assert.Contains("already in progress", await member.GetStringAsync(GetLocalRedirect(duplicate)));
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            var owner = await db.Users.Where(user => user.UserName == "managedMember").Select(user => user.Id).SingleAsync();
            db.CoachReviews.Add(CoachFeedback(owner, 1, "Saved while the provider was working"));
            await db.SaveChangesAsync();
        };
        using var superseded = await PostCoachAsync(member, details, "GenerateCoach", requestFields);
        var supersededPage = await member.GetStringAsync(GetLocalRedirect(superseded));
        Assert.Contains("response was not saved", supersededPage);
        Assert.Contains("Saved while the provider was working", supersededPage);

        duringReview = null;
        using var outdatedReview = await PostCoachAsync(member, details, "GenerateCoach", requestFields);
        Assert.Contains("The saved feedback changed", await member.GetStringAsync(GetLocalRedirect(outdatedReview)));
        Assert.Equal(4, calls.Count);
        requestFields["reviewVersion"] = CoachHiddenValue(supersededPage, "reviewVersion");
        using var saved = await PostCoachAsync(member, details, "GenerateCoach", requestFields,
            configure: request => request.Headers.Add("X-Coach-Feedback", "1"));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var savedFragment = await saved.Content.ReadAsStringAsync();
        Assert.Contains("<h4>Strengths</h4>", savedFragment);
        Assert.DoesNotContain("<h1>", savedFragment);
        Assert.Contains("provider;dur=", Assert.Single(saved.Headers.GetValues("Server-Timing")));
        var savedVersion = Assert.Single(saved.Headers.GetValues("X-Coach-Review-Version"));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            var review = await db.CoachReviews.SingleAsync();
            Assert.Equal("Connected", review.Origin);
            Assert.Equal("hermes-agent", review.Model);
            Assert.Equal(review.Version.ToString(), savedVersion);
            Assert.Equal(1, review.PromptVersion);
            Assert.Equal(1, review.SchemaVersion);
            Assert.Equal(64, review.InputRevision!.Length);
            Assert.DoesNotContain("private reasoning", review.Markdown);
            Assert.All(db.CoachConnections, connection =>
            {
                Assert.NotNull(connection.ProtectedCredential);
                Assert.DoesNotContain("test-", connection.ProtectedCredential);
            });
        }

        version = CoachHiddenValue(await member.GetStringAsync(AiConnectionsPath), "version");
        using var switchBack = await PostCoachAsync(member, SettingsPath, "SaveCoachUsage",
            new() { ["connectionVersion"] = version, ["connected"] = "false" });
        Assert.Equal(SettingsPath, GetLocalRedirect(switchBack));
        var copySettings = await member.GetStringAsync(SettingsPath);
        Assert.Contains("<option selected=\"selected\">Gemini</option>", copySettings);
        Assert.DoesNotContain("Manage AI Connections", copySettings);
        version = CoachHiddenValue(await member.GetStringAsync(AiConnectionsPath), "version");
        using var missingKey = await PostCoachAsync(member, AiConnectionsPath, "Save",
            new() { ["version"] = version, ["destination"] = CoachChoice(connectionPage, "other/other-model") });
        var missingKeyPage = await missingKey.Content.ReadAsStringAsync();
        Assert.Contains("Enter a credential for this destination", missingKeyPage);
        Assert.DoesNotContain("placeholder=", Regex.Match(missingKeyPage, "<input[^>]*id=\"coach-credential\"[^>]*>").Value);
        Assert.Equal(5, calls.Count);

        using var changedKey = await PostCoachAsync(member, AiConnectionsPath, "Save",
            new()
            {
                ["version"] = version, ["destination"] = CoachChoice(connectionPage, "hermes/hermes-agent"),
                ["credential"] = "replacement-key"
            });
        Assert.Equal(AiConnectionsPath, GetLocalRedirect(changedKey));
        version = CoachHiddenValue(await member.GetStringAsync(AiConnectionsPath), "version");
        using var retest = await PostCoachAsync(member, AiConnectionsPath, "Test", new() { ["version"] = version });
        Assert.Equal(AiConnectionsPath, GetLocalRedirect(retest));
        Assert.Equal("replacement-key", calls[^1].Credential);

        using var disconnected = await PostCoachAsync(member, AiConnectionsPath, "Disconnect",
            new() { ["version"] = version });
        Assert.Equal(AiConnectionsPath, GetLocalRedirect(disconnected));
        var disconnectedPage = await member.GetStringAsync(details);
        Assert.Contains("Paste feedback", disconnectedPage);
        Assert.Contains("Steady speed", disconnectedPage);
        await using var finalScope = app.Services.CreateAsyncScope();
        var finalDatabase = finalScope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var remainingUserId = await finalDatabase.CoachConnections.Select(connection => connection.UserId).SingleAsync();
        Assert.Equal(await CoachAdminIdAsync(finalDatabase), remainingUserId);
    }

    [Fact]
    public async Task GeminiCoachUsesNativeModelMetadataAndSavesOnlyVisibleText()
    {
        using var app = new AccountApp(_storage.FullName, configure: builder => builder.ConfigureServices(services =>
            services.AddHttpClient("CoachProvider").ConfigurePrimaryHttpMessageHandler(() => new CoachTestTransport(
                async (request, cancellationToken) =>
                {
                    Assert.Equal("test-gemini-key", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
                    Assert.Null(request.Headers.Authorization);
                    Assert.Empty(request.RequestUri!.Query);
                    if (request.Method == HttpMethod.Get)
                    {
                        Assert.Equal("/v1beta/models/gemini-test", request.RequestUri.AbsolutePath);
                        Assert.Null(request.Content);
                        return CoachProviderJson("""{"name":"models/gemini-test","supportedGenerationMethods":["generateContent"]}""");
                    }

                    Assert.Equal("/v1beta/models/gemini-test:generateContent", request.RequestUri.AbsolutePath);
                    using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                    var turn = payload.RootElement.GetProperty("contents")[0];
                    Assert.Equal("user", turn.GetProperty("role").GetString());
                    Assert.Contains("schemaVersion", turn.GetProperty("parts")[0].GetProperty("text").GetString());
                    return CoachProviderJson("""
                        {"candidates":[{"finishReason":"STOP","content":{"parts":[{"text":"hidden","thought":true},{"text":"## Strengths\n"},{"text":"Steady speed"}]}}]}
                        """);
                }))), hostSettings: new Dictionary<string, string?>
        {
            ["Coach:Endpoints:gemini:Kind"] = "Gemini",
            ["Coach:Endpoints:gemini:BaseUrl"] = "https://generativelanguage.googleapis.com/v1beta",
            ["Coach:Endpoints:gemini:Models:0"] = "gemini-test"
        });
        using var client = CreateClient(app);
        await CreateAndSignInAdminAsync(client);
        await SetCoachEnabledAsync(client, true);
        await SeedCoachSessionAsync(app, "localAdmin");
        var version = await SaveCoachConnectionAsync(client, "gemini/gemini-test", "test-gemini-key");
        using var test = await PostCoachAsync(client, AiConnectionsPath, "Test", new() { ["version"] = version });
        Assert.Equal(AiConnectionsPath, GetLocalRedirect(test));
        await SetConnectedCoachMethodAsync(client, version);
        var path = CoachPath(1);
        var details = $"/Sessions/1?sourceId={CoachSource}";
        var connectionVersion = CoachHiddenValue(await client.GetStringAsync(details), "connectionVersion");
        using var saved = await PostCoachAsync(client, details, "GenerateCoach", new() { ["connectionVersion"] = connectionVersion });
        Assert.Contains("Steady speed", await client.GetStringAsync(GetLocalRedirect(saved)));
        var original = await client.GetStringAsync(path + "&handler=OriginalFeedback");
        Assert.Equal("## Strengths\nSteady speed", CoachTextarea(original, "coach-original").TrimStart('\n'));
    }

    private static string CoachChoice(string html, string destination)
    {
        var match = Regex.Match(html, $"""<option value="({Regex.Escape(destination)}\|[^"]+)" """);
        Assert.True(match.Success, $"The {destination} option was missing.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static async Task<string> SaveCoachConnectionAsync(HttpClient client, string destination, string credential, bool activate = false)
    {
        var choice = CoachChoice(await client.GetStringAsync(AiConnectionsPath), destination);
        using var saved = await PostCoachAsync(client, AiConnectionsPath, "Save",
            new() { ["destination"] = choice, ["credential"] = credential, ["activate"] = activate.ToString() });
        Assert.Equal(AiConnectionsPath, GetLocalRedirect(saved));
        return CoachHiddenValue(await client.GetStringAsync(AiConnectionsPath), "version");
    }

    private static async Task SetConnectedCoachMethodAsync(HttpClient client, string version)
    {
        using var result = await PostCoachAsync(client, SettingsPath, "SaveCoachUsage",
            new() { ["connectionVersion"] = version, ["connected"] = "true" });
        Assert.Equal(SettingsPath, GetLocalRedirect(result));
    }

    private static string CoachHiddenValue(string html, string name)
    {
        var match = Regex.Match(html, $"name=\"{name}\" value=\"([^\"]+)\"");
        Assert.True(match.Success, $"The {name} form field was missing.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static HttpResponseMessage CoachProviderJson(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class CoachTestTransport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
