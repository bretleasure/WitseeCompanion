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
    private const string ArchiveSyncAdminPath = "/Admin/ArchiveSync";

    [Fact]
    public async Task AdministratorSyncIntervalAppliesToAllConnectedAccountsAndSurvivesRestart()
    {
        var listRequests = new ConcurrentDictionary<string, int>();

        Task<HttpResponseMessage> Reply(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(ArchiveSessionsPath, request.RequestUri!.AbsolutePath);
            var token = request.Headers.Authorization?.Parameter;
            Assert.NotNull(token);
            listRequests.AddOrUpdate(token, 1, (_, count) => count + 1);
            return Task.FromResult(WitseeReply(HttpStatusCode.OK, """{"items":[]}"""));
        }

        using (var app = new AccountApp(_storage.FullName, Reply, syncIntervalMinutes: null))
        using (var admin = CreateClient(app))
        using (var member = CreateClient(app))
        {
            await CreateAndSignInAdminAsync(admin);
            Assert.Contains("name=\"IntervalMinutes\" value=\"60\"", await admin.GetStringAsync(ArchiveSyncAdminPath));
            var adminToken = await ReadFormTokenAsync(admin, ArchiveSyncAdminPath);
            using var invalid = await PostPollingIntervalAsync(admin, adminToken, "-1");
            Assert.Contains("Enter a whole number of minutes", await invalid.Content.ReadAsStringAsync());
            using var disabled = await PostPollingIntervalAsync(admin, adminToken, "0");
            Assert.Equal(ArchiveSyncAdminPath, GetLocalRedirect(disabled));

            await using var scope = app.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            Assert.True((await users.CreateAsync(new IdentityUser("syncMember"), Password)).Succeeded);
            using var memberLogin = await SignInAsync(member, "syncMember", SettingsPath);
            Assert.Equal(SettingsPath, GetLocalRedirect(memberLogin));
            using var denied = await member.GetAsync(ArchiveSyncAdminPath);
            Assert.StartsWith("/Account/AccessDenied", GetLocalRedirect(denied));
            var memberToken = await ReadFormTokenAsync(member, SettingsPath);
            using var memberPost = await PostPollingIntervalAsync(member, memberToken, "1");
            Assert.StartsWith("/Account/AccessDenied", GetLocalRedirect(memberPost));

            using var adminSaved = await PostWitseeSettingsAsync(admin, "Save", AdminWitseeToken);
            using var memberSaved = await PostWitseeSettingsAsync(member, "Save", MemberWitseeToken);
            Assert.Equal(SettingsPath, GetLocalRedirect(adminSaved));
            Assert.Equal(SettingsPath, GetLocalRedirect(memberSaved));

            var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            Assert.Equal(2, await database.WitseeCredentials.CountAsync());
            Assert.False(await database.WitseeCredentials.AnyAsync(item =>
                item.SyncRequestedAtUtc != null || item.LastSyncAttemptAtUtc != null));
            await ImportArchiveAsync(admin);
            Assert.Equal(2, listRequests[AdminWitseeToken]);
            Assert.Equal(1, listRequests[MemberWitseeToken]);

            var beforeRefresh = DateTime.UtcNow;
            await database.WitseeCredentials.ExecuteUpdateAsync(update =>
                update.SetProperty(item => item.LastSyncAttemptAtUtc, beforeRefresh.AddMinutes(-20)));
            using var enabled = await PostPollingIntervalAsync(admin, adminToken, "10");
            Assert.Equal(ArchiveSyncAdminPath, GetLocalRedirect(enabled));

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (await database.WitseeCredentials.CountAsync(
                item => item.LastSyncAttemptAtUtc >= beforeRefresh, timeout.Token) != 2)
            {
                await Task.Delay(25, timeout.Token);
            }

            Assert.Equal(3, listRequests[AdminWitseeToken]);
            Assert.Equal(2, listRequests[MemberWitseeToken]);
        }

        using var restarted = new AccountApp(_storage.FullName, Reply, syncIntervalMinutes: 0);
        using var returningAdmin = CreateClient(restarted);
        using var login = await SignInAsync(returningAdmin, "localAdmin", ArchiveSyncAdminPath);
        Assert.Equal(ArchiveSyncAdminPath, GetLocalRedirect(login));
        Assert.Contains("name=\"IntervalMinutes\" value=\"10\"", await returningAdmin.GetStringAsync(ArchiveSyncAdminPath));
    }

    private static async Task<HttpResponseMessage> PostPollingIntervalAsync(HttpClient client, string token, string minutes)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["IntervalMinutes"] = minutes
        });
        return await client.PostAsync(ArchiveSyncAdminPath, form);
    }
}
