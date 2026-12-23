using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Accounts.Oidc;

public sealed class OidcAccounts(
    CompanionDbContext database, UserManager<IdentityUser> users, OidcSettingsStore settings)
{
    internal Task<bool> HasLinkAsync(string issuer, string userId, CancellationToken cancellationToken) =>
        database.UserLogins.AnyAsync(login => login.LoginProvider == LoginProvider(issuer) && login.UserId == userId,
            cancellationToken);

    internal async Task<bool> LinkAsync(
        ActiveOidcSettings provider, IdentityUser administrator, string subject, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var loginProvider = LoginProvider(provider.Issuer);
        if (!await settings.IsCurrentAsync(provider.Revision, cancellationToken) ||
            !await users.IsInRoleAsync(administrator, AccountAccess.Administrator) ||
            await HasLinkAsync(provider.Issuer, administrator.Id, cancellationToken) ||
            await users.FindByLoginAsync(loginProvider, subject) is not null)
        {
            return false;
        }

        var linked = await users.AddLoginAsync(administrator,
            new UserLoginInfo(loginProvider, subject, OidcSettingsView.DefaultProviderName));
        if (!linked.Succeeded)
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    internal async Task<IdentityUser?> FindOrCreateAsync(
        ActiveOidcSettings provider, string subject, string? preferredName, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (!await settings.IsCurrentAsync(provider.Revision, cancellationToken))
        {
            return null;
        }

        var loginProvider = LoginProvider(provider.Issuer);
        var user = await users.FindByLoginAsync(loginProvider, subject);
        if (user is null)
        {
            var prefix = new string((preferredName ?? "").Where(character =>
                char.IsAsciiLetterOrDigit(character) || character is '-' or '_').Take(32).ToArray());
            user = new IdentityUser($"{(prefix.Length == 0 ? "oidc-user" : prefix)}-{Guid.NewGuid():N}");
            if (!(await users.CreateAsync(user)).Succeeded ||
                !(await users.AddLoginAsync(user, new UserLoginInfo(loginProvider, subject, OidcSettingsView.DefaultProviderName))).Succeeded)
            {
                return null;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return user;
    }

    internal static string LoginProvider(string issuer) => "oidc:" + issuer;
}
