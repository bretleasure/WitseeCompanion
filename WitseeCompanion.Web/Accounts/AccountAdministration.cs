using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Accounts.Oidc;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Accounts;

public sealed record ManagedAccount(string Id, string Name, bool IsAdministrator, bool HasPassword, bool HasProviderLogin);

internal enum AccountChange
{
    MakeUser,
    MakeAdmin,
    ClearData,
    Delete
}

internal enum AccountChangeResult
{
    Changed,
    Unchanged,
    NotFound,
    Forbidden,
    LastLocalAdministrator,
    LastProviderAdministrator,
    Failed
}

public sealed class AccountAdministration(
    CompanionDbContext database, UserManager<IdentityUser> users, WitseeCredentialService credentials)
{
    internal Task<List<ManagedAccount>> ListAsync(CancellationToken cancellationToken) =>
        ProjectAccounts(database.Users.OrderBy(user => user.UserName ?? user.Id).ThenBy(user => user.Id))
            .ToListAsync(cancellationToken);

    internal Task<ManagedAccount?> FindAsync(string userId, CancellationToken cancellationToken) =>
        ProjectAccounts(database.Users.Where(user => user.Id == userId)).SingleOrDefaultAsync(cancellationToken);

    internal async Task<AccountChangeResult> ApplyAsync(
        ClaimsPrincipal actor, string userId, AccountChange change, CancellationToken cancellationToken)
    {
        try
        {
            // Serialize access checks and mutations so two admins cannot both remove the remaining recovery accounts.
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var administrators = AdministratorIds();
            var actorId = users.GetUserId(actor);
            var securityStamp = actor.FindFirstValue(users.Options.ClaimsIdentity.SecurityStampClaimType);
            if (actorId is null || securityStamp is null || !await database.Users.AnyAsync(
                user => user.Id == actorId && user.SecurityStamp == securityStamp && administrators.Contains(user.Id),
                cancellationToken))
            {
                return AccountChangeResult.Forbidden;
            }

            var user = await users.FindByIdAsync(userId);
            if (user is null)
            {
                return AccountChangeResult.NotFound;
            }

            var isAdministrator = await administrators.ContainsAsync(userId, cancellationToken);
            if ((change == AccountChange.MakeAdmin && isAdministrator) ||
                (change == AccountChange.MakeUser && !isAdministrator))
            {
                return AccountChangeResult.Unchanged;
            }

            if (isAdministrator && change is AccountChange.MakeUser or AccountChange.Delete &&
                await GetRemovalRestrictionAsync(user, administrators, cancellationToken) is { } restriction)
            {
                return restriction;
            }

            switch (change)
            {
                case AccountChange.MakeAdmin:
                case AccountChange.MakeUser:
                    var roleChange = change == AccountChange.MakeAdmin
                        ? await users.AddToRoleAsync(user, AccountAccess.Administrator)
                        : await users.RemoveFromRoleAsync(user, AccountAccess.Administrator);
                    if (!roleChange.Succeeded || !(await users.UpdateSecurityStampAsync(user)).Succeeded)
                    {
                        return AccountChangeResult.Failed;
                    }
                    break;

                case AccountChange.ClearData:
                    await ClearDataAsync(userId, cancellationToken);
                    break;

                case AccountChange.Delete:
                    // The credential's archive source FK uses NoAction. Remove it before deleting the user and cascading.
                    await credentials.RemoveAsync(userId, cancellationToken);
                    if (!(await users.DeleteAsync(user)).Succeeded)
                    {
                        return AccountChangeResult.Failed;
                    }
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(change));
            }

            await transaction.CommitAsync(cancellationToken);
            return AccountChangeResult.Changed;
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException)
        {
            return AccountChangeResult.Failed;
        }
    }

    private IQueryable<string> AdministratorIds() =>
        from membership in database.UserRoles
        join role in database.Roles on membership.RoleId equals role.Id
        where role.Name == AccountAccess.Administrator
        select membership.UserId;

    private IQueryable<ManagedAccount> ProjectAccounts(IQueryable<IdentityUser> accounts)
    {
        var administrators = AdministratorIds();
        return accounts.Select(user => new ManagedAccount(user.Id, user.UserName ?? user.Id,
            administrators.Contains(user.Id), user.PasswordHash != null,
            database.UserLogins.Any(login => login.UserId == user.Id)));
    }

    private async Task<AccountChangeResult?> GetRemovalRestrictionAsync(
        IdentityUser user, IQueryable<string> administrators, CancellationToken cancellationToken)
    {
        var otherAdministrators = administrators.Where(id => id != user.Id);
        if (user.PasswordHash is not null && !await database.Users.AnyAsync(
            other => otherAdministrators.Contains(other.Id) && other.PasswordHash != null, cancellationToken))
        {
            return AccountChangeResult.LastLocalAdministrator;
        }

        var issuer = await database.OidcSettings
            .Where(settings => settings.Id == OidcSettings.SingletonId && settings.Enabled && settings.DisablePasswordLogin)
            .Select(settings => settings.Issuer).SingleOrDefaultAsync(cancellationToken);
        if (issuer is not null)
        {
            var provider = OidcAccounts.LoginProvider(issuer);
            var links = database.UserLogins.Where(login => login.LoginProvider == provider);
            if (await links.AnyAsync(login => login.UserId == user.Id, cancellationToken) &&
                !await links.AnyAsync(login => otherAdministrators.Contains(login.UserId), cancellationToken))
            {
                return AccountChangeResult.LastProviderAdministrator;
            }
        }

        return null;
    }

    private async Task ClearDataAsync(string userId, CancellationToken cancellationToken)
    {
        // Removing the credential first invalidates queued and in-progress imports in this transaction.
        await credentials.RemoveAsync(userId, cancellationToken);
        // Sources cascade to sessions, throws, and local deletion records.
        await database.ArchiveSources.Where(item => item.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await database.BallPhotos.Where(item => item.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await database.BaselineExclusions.Where(item => item.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await database.MeasurementPreferences.Where(item => item.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await database.CoachPreferences.Where(item => item.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await database.CoachConnections.Where(item => item.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await database.CoachProviderDefinitions.Where(item => item.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await database.ThrowColumnPreferences.Where(item => item.UserId == userId).ExecuteDeleteAsync(cancellationToken);
    }

    internal static string ErrorMessage(AccountChangeResult result) => result switch
    {
        AccountChangeResult.LastLocalAdministrator => "Keep at least one administrator who can sign in with a local password.",
        AccountChangeResult.LastProviderAdministrator => "Keep an administrator linked to the active provider while password sign-in is disabled.",
        _ => "Companion could not save the account change. Try again."
    };
}
