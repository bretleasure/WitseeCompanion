using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace WitseeCompanion.Web.Accounts.Oidc;

public sealed class OidcLinkSession(
    SignInManager<IdentityUser> signIn, UserManager<IdentityUser> users, OidcRuntime runtime, OidcSettingsStore settings)
{
    internal const string UserId = "oidc.link-user";
    internal const string SessionId = "oidc.link-session";
    internal const string Confirmation = "oidc.link-confirmation";

    internal static AuthenticationProperties CreateAttempt(string userId, string sessionId, string revision)
    {
        var attempt = new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(5) };
        attempt.Items[UserId] = userId;
        attempt.Items[SessionId] = sessionId;
        attempt.Items[OidcHost.ChallengeRevision] = revision;
        return attempt;
    }

    internal static bool IsAdminAttempt(AuthenticationProperties? properties) => properties?.Items.ContainsKey(UserId) == true;

    internal async Task<IdentityUser?> ValidateAsync(
        HttpContext context, AuthenticationProperties? attempt, CancellationToken cancellationToken)
    {
        if (attempt?.ExpiresUtc is not { } expiry || expiry <= DateTimeOffset.UtcNow ||
            !attempt.Items.TryGetValue(UserId, out var userId) || userId is null ||
            !attempt.Items.TryGetValue(SessionId, out var sessionId) || sessionId is null ||
            !attempt.Items.TryGetValue(OidcHost.ChallengeRevision, out var revision) ||
            revision is null || revision != runtime.ActiveRevision ||
            !await settings.IsCurrentAsync(revision, cancellationToken))
        {
            return null;
        }

        var authentication = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!authentication.Succeeded || authentication.Principal is not { } principal ||
            authentication.Properties?.GetString(OidcHost.ApplicationSession) != sessionId ||
            users.GetUserId(principal) != userId)
        {
            return null;
        }

        var administrator = await signIn.ValidateSecurityStampAsync(principal);
        return administrator is not null && await users.IsInRoleAsync(administrator, AccountAccess.Administrator)
            ? administrator
            : null;
    }
}
