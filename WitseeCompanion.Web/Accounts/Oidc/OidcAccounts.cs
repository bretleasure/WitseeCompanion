using Microsoft.AspNetCore.Identity;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Accounts.Oidc;

public sealed class OidcAccounts(
    CompanionDbContext database, UserManager<IdentityUser> users, OidcSettingsStore settings)
{
    internal async Task<IdentityUser?> FindOrCreateAsync(
        ActiveOidcSettings provider, string subject, string? preferredName, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (!await settings.IsCurrentAsync(provider.Revision, cancellationToken))
        {
            return null;
        }

        var loginProvider = "oidc:" + provider.Issuer;
        var user = await users.FindByLoginAsync(loginProvider, subject);
        if (user is null)
        {
            var prefix = new string((preferredName ?? "").Where(character =>
                char.IsAsciiLetterOrDigit(character) || character is '-' or '_').Take(32).ToArray());
            user = new IdentityUser($"{(prefix.Length == 0 ? "oidc-user" : prefix)}-{Guid.NewGuid():N}");
            if (!(await users.CreateAsync(user)).Succeeded ||
                !(await users.AddLoginAsync(user, new UserLoginInfo(loginProvider, subject, "OpenID Connect"))).Succeeded)
            {
                return null;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return user;
    }
}
