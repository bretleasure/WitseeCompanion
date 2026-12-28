using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WitseeCompanion.Web.Data;
using Xunit;

namespace WitseeCompanion.Tests;

public sealed partial class LocalAccountTests
{
    private const string AdminUsersPath = "/Admin/Users";

    [Fact]
    public async Task AdministratorCanChangeRolesAndOldSessionsLoseAccess()
    {
        using var app = new AccountApp(_storage.FullName);
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        var memberId = await CreateManagedMemberAsync(app);
        var list = await admin.GetStringAsync(AdminUsersPath);
        Assert.Contains("managedMember", list);
        Assert.Contains($"{AdminUsersPath}/{memberId}/clear-data", list);
        Assert.Contains($"{AdminUsersPath}/{memberId}/delete", list);

        using var memberLogin = await SignInAsync(member, "managedMember", "/");
        Assert.Equal("/", GetLocalRedirect(memberLogin));
        using var deniedList = await member.GetAsync(AdminUsersPath);
        Assert.StartsWith("/Account/AccessDenied", GetLocalRedirect(deniedList));
        using var deniedConfirmation = await member.GetAsync($"{AdminUsersPath}/{memberId}/delete");
        Assert.StartsWith("/Account/AccessDenied", GetLocalRedirect(deniedConfirmation));

        var memberToken = await ReadFormTokenAsync(member, "/");
        using var deniedRole = await PostUserRoleAsync(member, memberId, true, memberToken);
        Assert.StartsWith("/Account/AccessDenied", GetLocalRedirect(deniedRole));
        using var deniedDelete = await PostArchiveDeletionAsync(member, $"{AdminUsersPath}/{memberId}/delete", memberToken);
        Assert.StartsWith("/Account/AccessDenied", GetLocalRedirect(deniedDelete));

        using var noToken = await PostUserRoleAsync(admin, memberId, true, null);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        var adminToken = await ReadFormTokenAsync(admin, AdminUsersPath);
        using var promoted = await PostUserRoleAsync(admin, memberId, true, adminToken);
        Assert.Equal(AdminUsersPath, GetLocalRedirect(promoted));
        using var priorSession = await member.GetAsync("/");
        Assert.StartsWith(LocalLoginPage, GetLocalRedirect(priorSession));

        using var promotedLogin = await SignInAsync(member, "managedMember", AdminUsersPath);
        Assert.Equal(AdminUsersPath, GetLocalRedirect(promotedLogin));
        using var access = await member.GetAsync(AdminUsersPath);
        Assert.Equal(HttpStatusCode.OK, access.StatusCode);
        using var demoted = await PostUserRoleAsync(admin, memberId, false, adminToken);
        Assert.Equal(AdminUsersPath, GetLocalRedirect(demoted));
        using var staleAdmin = await member.GetAsync(AdminUsersPath);
        Assert.StartsWith(LocalLoginPage, GetLocalRedirect(staleAdmin));

        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var adminId = await database.Users.Where(user => user.UserName == "localAdmin").Select(user => user.Id).SingleAsync();
        using var blockedDemotion = await PostUserRoleAsync(admin, adminId, false, adminToken);
        Assert.Contains("Keep at least one administrator", await blockedDemotion.Content.ReadAsStringAsync());
        using var blockedDeletion = await PostArchiveDeletionAsync(admin, $"{AdminUsersPath}/{adminId}/delete", adminToken);
        Assert.Contains("Keep at least one administrator", await blockedDeletion.Content.ReadAsStringAsync());
        using var stillAdmin = await admin.GetAsync(AdminUsersPath);
        Assert.Equal(HttpStatusCode.OK, stillAdmin.StatusCode);
    }

    [Fact]
    public async Task ClearingAndDeletingAnAccountRemoveItsDataWithoutRecreatingAnInFlightImport()
    {
        var importStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishImport = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pauseNext = 0;
        async Task<HttpResponseMessage> Reply(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsolutePath == ArchiveSessionsPath + "/501/throws" &&
                Interlocked.Exchange(ref pauseNext, 0) == 1)
            {
                importStarted.TrySetResult();
                await finishImport.Task.WaitAsync(cancellationToken);
            }

            return DeletionFixture(request);
        }

        using var app = new AccountApp(_storage.FullName, Reply);
        using var admin = CreateClient(app);
        using var member = CreateClient(app);
        await CreateAndSignInAdminAsync(admin);
        var memberId = await CreateManagedMemberAsync(app);
        using var memberLogin = await SignInAsync(member, "managedMember", "/");
        Assert.Equal("/", GetLocalRedirect(memberLogin));

        await SaveTokenAndImportAsync(admin, AdminWitseeToken);
        await SaveTokenAndImportAsync(member, MemberWitseeToken);
        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var adminId = await database.Users.Where(user => user.UserName == "localAdmin").Select(user => user.Id).SingleAsync();
        await SeedManagedPreferencesAsync(database, adminId);
        await SeedManagedPreferencesAsync(database, memberId);

        var clearPath = $"{AdminUsersPath}/{memberId}/clear-data";
        Assert.Contains("<strong>managedMember</strong>", await admin.GetStringAsync(clearPath));
        var clearToken = await ReadFormTokenAsync(admin, clearPath);
        using var noConfirmation = await admin.PostAsync(clearPath, new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, noConfirmation.StatusCode);

        Interlocked.Exchange(ref pauseNext, 1);
        await QueueRecheckAsync(member);
        try
        {
            await importStarted.Task.WaitAsync(TimeSpan.FromSeconds(15));
            using var cleared = await PostArchiveDeletionAsync(admin, clearPath, clearToken);
            Assert.Equal(AdminUsersPath, GetLocalRedirect(cleared));
            await QueueRecheckAsync(admin);
        }
        finally
        {
            finishImport.TrySetResult();
        }

        // The single worker must finish the invalidated import before it can finish the admin's queued sync.
        await WaitForArchiveSyncAsync(admin);
        await AssertManagedDataAsync(database, memberId, expected: false);
        await AssertManagedDataAsync(database, adminId, expected: true);
        using var stillSignedIn = await member.GetAsync(SettingsPath);
        Assert.Equal(HttpStatusCode.OK, stillSignedIn.StatusCode);
        Assert.DoesNotContain("Preferred AI chat for copy and paste", await stillSignedIn.Content.ReadAsStringAsync());
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        Assert.Equal(memberId, (await users.FindByLoginAsync("oidc:https://managed.example.test", "member-subject"))?.Id);

        await SaveTokenAndImportAsync(member, MemberWitseeToken);
        await SeedManagedPreferencesAsync(database, memberId);
        var deletePath = $"{AdminUsersPath}/{memberId}/delete";
        Assert.Contains("<strong>managedMember</strong>", await admin.GetStringAsync(deletePath));
        var deleteToken = await ReadFormTokenAsync(admin, deletePath);
        using var deleted = await PostArchiveDeletionAsync(admin, deletePath, deleteToken);
        Assert.Equal(AdminUsersPath, GetLocalRedirect(deleted));
        await AssertManagedDataAsync(database, memberId, expected: false);
        await AssertManagedDataAsync(database, adminId, expected: true);
        Assert.False(await database.Users.AnyAsync(user => user.Id == memberId));
        Assert.False(await database.UserLogins.AnyAsync(login => login.UserId == memberId));
        using var revoked = await member.GetAsync("/");
        Assert.StartsWith(LocalLoginPage, GetLocalRedirect(revoked));
    }

    private static async Task<string> CreateManagedMemberAsync(AccountApp app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var member = new IdentityUser("managedMember");
        Assert.True((await users.CreateAsync(member, Password)).Succeeded);
        var login = new UserLoginInfo("oidc:https://managed.example.test", "member-subject", "OpenID Connect");
        Assert.True((await users.AddLoginAsync(member, login)).Succeeded);
        return member.Id;
    }

    private static async Task<HttpResponseMessage> PostUserRoleAsync(
        HttpClient client, string userId, bool administrator, string? token)
    {
        var fields = new Dictionary<string, string>
        {
            ["userId"] = userId,
            ["administrator"] = administrator.ToString()
        };
        if (token is not null)
        {
            fields["__RequestVerificationToken"] = token;
        }

        using var form = new FormUrlEncodedContent(fields);
        return await client.PostAsync(AdminUsersPath + "?handler=Role", form);
    }

    private static async Task SaveTokenAndImportAsync(HttpClient client, string token)
    {
        using var saved = await PostWitseeSettingsAsync(client, "Save", token);
        Assert.Equal(SettingsPath, GetLocalRedirect(saved));
        await ImportArchiveAsync(client);
    }

    private static async Task QueueRecheckAsync(HttpClient client)
    {
        var token = await ReadFormTokenAsync(client, SettingsPath);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["recheck"] = "true"
        });
        using var queued = await client.PostAsync(SettingsPath + "?handler=Import", form);
        Assert.Equal(SettingsPath, GetLocalRedirect(queued));
    }

    private static async Task SeedManagedPreferencesAsync(CompanionDbContext database, string userId)
    {
        var sourceId = await database.ArchiveSources.Where(source => source.UserId == userId)
            .Select(source => source.Id).SingleAsync();
        database.ArchivedDeletions.Add(new ArchivedDeletion { UserId = userId, SourceId = sourceId, SessionId = 999 });
        database.BallPhotos.Add(new BallPhoto { UserId = userId, SourceId = sourceId, BallId = 8, Image = [1] });
        database.BaselineExclusions.Add(new BaselineExclusion { UserId = userId, SourceId = sourceId, SessionId = 501 });
        database.MeasurementPreferences.Add(new MeasurementPreference { UserId = userId });
        database.ThrowColumnPreferences.Add(new ThrowColumnPreference { UserId = userId, ColumnKeys = "[]" });
        database.CoachPreferences.Add(new CoachPreference { UserId = userId, PreferredChat = "Gemini" });
        var personalProvider = new CoachProviderDefinition
        {
            UserId = userId, Label = "Personal provider", Kind = "OpenAICompatible",
            BaseUrl = "https://provider.example/v1/", Models = "test"
        };
        database.CoachProviderDefinitions.Add(personalProvider);
        database.CoachConnections.Add(new CoachConnection
        {
            UserId = userId, EndpointId = $"ui:{personalProvider.Id:N}", Destination = personalProvider.BaseUrl,
            ProviderKind = personalProvider.Kind, Model = personalProvider.Models, Version = Guid.NewGuid()
        });
        database.SessionNotes.Add(new SessionNote { UserId = userId, SourceId = sourceId, SessionId = 501, Text = "Practice" });
        database.CoachReviews.Add(new CoachReview { UserId = userId, SourceId = sourceId, SessionId = 501, Markdown = "A goal" });
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();
    }

    private static async Task AssertManagedDataAsync(CompanionDbContext database, string userId, bool expected)
    {
        Assert.Equal(expected, await database.WitseeCredentials.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.ArchiveSources.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.ArchivedSessions.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.ArchivedThrows.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.ArchivedDeletions.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.BallPhotos.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.BaselineExclusions.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.MeasurementPreferences.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.ThrowColumnPreferences.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.CoachPreferences.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.CoachConnections.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.CoachProviderDefinitions.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.SessionNotes.AnyAsync(item => item.UserId == userId));
        Assert.Equal(expected, await database.CoachReviews.AnyAsync(item => item.UserId == userId));
    }
}
