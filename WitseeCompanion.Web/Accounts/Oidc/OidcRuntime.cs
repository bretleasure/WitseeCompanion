using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;

namespace WitseeCompanion.Web.Accounts.Oidc;

public sealed class OidcRuntime(IOptionsMonitorCache<OpenIdConnectOptions> options)
{
    private readonly SemaphoreSlim _reload = new(1, 1);
    private volatile ActiveOidcSettings? _active;

    internal ActiveOidcSettings? Active => _active;
    public string? ActiveRevision => Active?.Revision;

    internal async Task ReloadAsync(OidcSettingsStore settings, CancellationToken cancellationToken)
    {
        // Serialize reads so concurrent saves cannot publish revisions out of order.
        await _reload.WaitAsync(cancellationToken);
        try
        {
            var provider = await settings.LoadActiveAsync(cancellationToken);
            if (provider?.Revision != ActiveRevision)
            {
                _active = provider;
                options.TryRemove(OidcHost.Scheme);
            }
        }
        finally
        {
            _reload.Release();
        }
    }

    internal Task<bool> CanSignInAsync(OidcSettingsStore settings, CancellationToken cancellationToken) =>
        Active is { } active ? settings.IsCurrentAsync(active.Revision, cancellationToken) : Task.FromResult(false);
}
