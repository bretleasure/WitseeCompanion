using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Accounts.Oidc;

public sealed record OidcSettingsView(
    bool Enabled, bool DisablePasswordLogin, string? ProviderName, string? Issuer, string? ClientId,
    string? PublicBaseUrl, bool HasSecret, string? Revision)
{
    internal static readonly OidcSettingsView Empty = new(false, false, null, null, null, null, false, null);
    internal const string DefaultProviderName = "OpenID Connect";
}

internal sealed record ActiveOidcSettings(
    string Issuer, string ClientId, string ClientSecret, string CallbackUrl, string Revision);

public sealed class OidcSettingsStore(CompanionDbContext database, IDataProtectionProvider protection, OidcHost host, OidcRuntime runtime)
{
    private readonly IDataProtector _secretProtector = protection.CreateProtector("WitseeCompanion.Web.OidcClientSecret.v1");

    public async Task<OidcSettingsView> ReadAsync(CancellationToken cancellationToken) =>
        await database.OidcSettings.Where(item => item.Id == OidcSettings.SingletonId)
            .Select(item => new OidcSettingsView(
                item.Enabled, item.DisablePasswordLogin, item.ProviderName, item.Issuer, item.ClientId,
                item.PublicBaseUrl, item.ProtectedSecret != null, item.Revision))
            .SingleOrDefaultAsync(cancellationToken) ?? OidcSettingsView.Empty;

    internal async Task<ActiveOidcSettings?> LoadActiveAsync(CancellationToken cancellationToken)
    {
        var saved = await database.OidcSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == OidcSettings.SingletonId, cancellationToken);
        var callbackUrl = OidcHost.BuildCallbackUrl(saved?.PublicBaseUrl ?? host.ConfiguredPublicBaseUrl);
        if (saved is not { Enabled: true, Issuer: { } issuer, ClientId: { Length: > 0 } clientId, ProtectedSecret: { } secret } ||
            callbackUrl is null || !OidcHost.IsIssuer(issuer))
        {
            return null;
        }

        try
        {
            return new ActiveOidcSettings(issuer, clientId, _secretProtector.Unprotect(secret), callbackUrl, saved.Revision);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    internal Task<bool> IsCurrentAsync(string revision, CancellationToken cancellationToken) =>
        database.OidcSettings.AnyAsync(item => item.Id == OidcSettings.SingletonId &&
            item.Enabled && item.Revision == revision, cancellationToken);

    internal async Task<(string Field, string Message)?> SaveAsync(
        bool enabled, bool disablePasswordLogin, string? providerName, string? issuer, string? clientId,
        string? publicBaseUrl, string? clientSecret, string? signedInProviderRevision, CancellationToken cancellationToken)
    {
        if (!enabled)
        {
            if (disablePasswordLogin)
            {
                return (nameof(disablePasswordLogin), "Activate OpenID Connect before turning off password sign-in.");
            }

            // Disabled controls are omitted from the form. Keep the registration for re-enabling.
            var revision = Guid.NewGuid().ToString("N");
            await database.OidcSettings.Where(item => item.Id == OidcSettings.SingletonId && item.Enabled)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(item => item.Enabled, false)
                    .SetProperty(item => item.DisablePasswordLogin, false)
                    .SetProperty(item => item.Revision, revision), cancellationToken);
            await runtime.ReloadAsync(this, CancellationToken.None);
            return null;
        }

        issuer = string.IsNullOrWhiteSpace(issuer) ? null : issuer.Trim();
        clientId = string.IsNullOrWhiteSpace(clientId) ? null : clientId.Trim();
        var publicOrigin = OidcHost.NormalizePublicBaseUrl(publicBaseUrl);

        if (!string.IsNullOrWhiteSpace(publicBaseUrl) && publicOrigin is null)
        {
            return (nameof(publicBaseUrl), "Enter the site address without a path, query, or fragment.");
        }

        if (issuer is not null && !OidcHost.IsIssuer(issuer))
        {
            return (nameof(issuer), "Enter an HTTPS issuer URL without a query or fragment.");
        }

        if (OidcHost.BuildCallbackUrl(publicOrigin ?? host.ConfiguredPublicBaseUrl) is null)
        {
            return (nameof(publicBaseUrl), "OpenID Connect needs an HTTPS base URL. Enter the HTTPS address where you open Companion.");
        }

        if (issuer is null)
        {
            return (nameof(issuer), "Enter the issuer URL from your identity provider.");
        }

        if (clientId is null)
        {
            return (nameof(clientId), "Enter the client ID from your identity provider.");
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var saved = await database.OidcSettings.FindAsync([OidcSettings.SingletonId], cancellationToken);
        var sameClient = saved?.Issuer == issuer && saved?.ClientId == clientId;
        var protectedSecret = sameClient ? saved?.ProtectedSecret : null;
        if (!string.IsNullOrEmpty(clientSecret))
        {
            protectedSecret = _secretProtector.Protect(clientSecret);
        }

        if (protectedSecret is null)
        {
            return (nameof(clientSecret), "Enter the client secret for this issuer and client ID.");
        }

        var providerChanged = saved is null || !saved.Enabled || !sameClient ||
            saved.ProtectedSecret != protectedSecret ||
            (saved.PublicBaseUrl ?? host.ConfiguredPublicBaseUrl) != (publicOrigin ?? host.ConfiguredPublicBaseUrl);

        if (disablePasswordLogin)
        {
            if (saved is not { Enabled: true } || saved.Revision != runtime.ActiveRevision)
            {
                return (nameof(disablePasswordLogin), "Activate OpenID Connect before turning off password sign-in.");
            }

            if (providerChanged)
            {
                return (nameof(disablePasswordLogin), "Keep password sign-in enabled while changing the provider configuration.");
            }

            if (!saved.DisablePasswordLogin && saved.Revision != signedInProviderRevision)
            {
                return (nameof(disablePasswordLogin), "Sign in to this administrator account with your provider before turning off password sign-in.");
            }
        }

        if (saved is null)
        {
            saved = new OidcSettings();
            database.OidcSettings.Add(saved);
        }
        else if (providerChanged)
        {
            saved.Revision = Guid.NewGuid().ToString("N");
        }

        saved.Enabled = true;
        saved.DisablePasswordLogin = disablePasswordLogin;
        saved.ProviderName = string.IsNullOrWhiteSpace(providerName) ? null : providerName.Trim();
        saved.Issuer = issuer;
        saved.ClientId = clientId;
        saved.PublicBaseUrl = publicOrigin;
        saved.ProtectedSecret = protectedSecret;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await runtime.ReloadAsync(this, CancellationToken.None);
        return null;
    }
}
