namespace WitseeCompanion.Web.Accounts.Oidc;

public sealed class OidcHost(IConfiguration configuration)
{
    internal const string Scheme = "OpenIdConnect";
    internal const string CallbackPath = "/signin-oidc";
    internal const string Backchannel = "OidcBackchannel";
    internal const string ChallengeRevision = "oidc.challenge-revision";
    internal const string SessionRevision = "oidc.session-revision";
    internal const string SessionDeadline = "oidc.session-deadline";
    internal const string ApplicationSession = "companion.session";
    internal const string SettingsPage = "/Admin/OpenIdConnect";
    internal const string ConnectionTest = "oidc.connection-test";
    internal const string TestedRevision = "oidc.tested-revision";
    internal const string LinkPage = "/Admin/LinkOpenIdConnect";

    internal bool AllowPasswordRecovery { get; } = configuration.GetValue<bool>("Oidc:AllowPasswordRecovery");

    internal string? ConfiguredPublicBaseUrl { get; } =
        ReadOrigin(configuration["Oidc:PublicBaseUrl"])?.GetLeftPart(UriPartial.Authority);

    internal static string? BuildCallbackUrl(string? publicBaseUrl) =>
        ReadOrigin(publicBaseUrl) is { } origin ? origin.GetLeftPart(UriPartial.Authority) + CallbackPath : null;

    internal static string? NormalizePublicBaseUrl(string? address) =>
        ReadAbsoluteUrl(address?.Trim()) is { AbsolutePath: "/", Query.Length: 0 } uri &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri.GetLeftPart(UriPartial.Authority)
            : null;

    private readonly Uri[] _trustedOrigins = configuration.GetSection("Oidc:TrustedOrigins").GetChildren()
        .Select(item => ReadOrigin(item.Value)).OfType<Uri>().ToArray();

    internal bool IsTrustedEndpoint(string? address, string issuer)
    {
        var endpoint = ReadHttpsUrl(address);
        var authority = ReadHttpsUrl(issuer);
        return endpoint is not null && authority is not null &&
            (SameOrigin(endpoint, authority) || _trustedOrigins.Any(origin => SameOrigin(endpoint, origin)));
    }

    internal static Uri? ReadHttpsUrl(string? address) =>
        ReadAbsoluteUrl(address) is { } uri && uri.Scheme == Uri.UriSchemeHttps ? uri : null;

    private static Uri? ReadAbsoluteUrl(string? address) =>
        address is not null && Uri.IsWellFormedUriString(address, UriKind.Absolute) &&
        Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.UserInfo.Length == 0 && uri.Host.Length > 0 && uri.Fragment.Length == 0
            ? uri
            : null;

    internal static bool IsIssuer(string? address) =>
        ReadHttpsUrl(address) is { Query.Length: 0 };

    private static Uri? ReadOrigin(string? address) =>
        ReadHttpsUrl(address) is { AbsolutePath: "/", Query.Length: 0 } uri ? uri : null;

    private static bool SameOrigin(Uri left, Uri right) =>
        left.Port == right.Port && string.Equals(left.IdnHost, right.IdnHost, StringComparison.OrdinalIgnoreCase);
}
