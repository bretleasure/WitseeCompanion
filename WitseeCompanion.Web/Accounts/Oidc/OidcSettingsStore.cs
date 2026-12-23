using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Accounts.Oidc;

public sealed record OidcSettingsView(
    bool Enabled, string? Issuer, string? ClientId, string? PublicBaseUrl, bool HasSecret, string? Revision);

internal sealed record ActiveOidcSettings(
    string Issuer, string ClientId, string ClientSecret, string CallbackUrl, string Revision);

public sealed class OidcSettingsStore(CompanionDbContext database, IDataProtectionProvider protection, OidcHost host)
{
    private readonly IDataProtector _secretProtector = protection.CreateProtector("WitseeCompanion.Web.OidcClientSecret.v1");

    public async Task<OidcSettingsView> ReadAsync(CancellationToken cancellationToken) =>
        await database.OidcSettings.Where(item => item.Id == OidcSettings.SingletonId)
            .Select(item => new OidcSettingsView(
                item.Enabled, item.Issuer, item.ClientId, item.PublicBaseUrl, item.ProtectedSecret != null, item.Revision))
            .SingleOrDefaultAsync(cancellationToken) ?? new OidcSettingsView(false, null, null, null, false, null);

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

    public async Task<string?> SaveAsync(
        bool enabled, string? issuer, string? clientId, string? publicBaseUrl, string? secret,
        CancellationToken cancellationToken)
    {
        issuer = string.IsNullOrWhiteSpace(issuer) ? null : issuer.Trim();
        clientId = string.IsNullOrWhiteSpace(clientId) ? null : clientId.Trim();
        var publicOrigin = OidcHost.NormalizePublicBaseUrl(publicBaseUrl);

        if (!string.IsNullOrWhiteSpace(publicBaseUrl) && publicOrigin is null)
        {
            return "Enter a public base URL with a scheme, hostname, and optional port.";
        }

        if (issuer is not null && !OidcHost.IsIssuer(issuer))
        {
            return "Enter an HTTPS issuer URL without a query or fragment.";
        }

        if (enabled && (issuer is null || clientId is null ||
            OidcHost.BuildCallbackUrl(publicOrigin ?? host.ConfiguredPublicBaseUrl) is null))
        {
            return "Set the issuer, client ID, and a public HTTPS base URL before enabling OpenID Connect.";
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var saved = await database.OidcSettings.FindAsync([OidcSettings.SingletonId], cancellationToken);
        var sameClient = saved?.Issuer == issuer && saved?.ClientId == clientId;
        var protectedSecret = sameClient ? saved?.ProtectedSecret : null;
        if (!string.IsNullOrEmpty(secret))
        {
            protectedSecret = _secretProtector.Protect(secret);
        }

        if (enabled && protectedSecret is null)
        {
            return "Enter the client secret for this issuer and client ID.";
        }

        if (saved is null)
        {
            saved = new OidcSettings();
            database.OidcSettings.Add(saved);
        }
        else if (saved.Enabled != enabled || !sameClient || saved.ProtectedSecret != protectedSecret ||
            saved.PublicBaseUrl != publicOrigin)
        {
            saved.Revision = Guid.NewGuid().ToString("N");
        }

        saved.Enabled = enabled;
        saved.Issuer = issuer;
        saved.ClientId = clientId;
        saved.PublicBaseUrl = publicOrigin;
        saved.ProtectedSecret = protectedSecret;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }
}
