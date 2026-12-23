namespace WitseeCompanion.Web.Accounts.Oidc;

public sealed class OidcRuntime
{
    internal ActiveOidcSettings? Active { get; private set; }

    public string? ActiveRevision => Active?.Revision;

    internal async Task InitializeAsync(OidcSettingsStore settings, CancellationToken cancellationToken)
    {
        Active = await settings.LoadActiveAsync(cancellationToken);
    }

    internal Task<bool> CanSignInAsync(OidcSettingsStore settings, CancellationToken cancellationToken) =>
        Active is { } active ? settings.IsCurrentAsync(active.Revision, cancellationToken) : Task.FromResult(false);
}
