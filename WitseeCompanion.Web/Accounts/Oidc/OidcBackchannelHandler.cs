namespace WitseeCompanion.Web.Accounts.Oidc;

internal sealed class OidcBackchannelHandler(OidcHost host, OidcRuntime runtime) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (runtime.Active is not { } provider || !host.IsTrustedEndpoint(request.RequestUri?.AbsoluteUri, provider.Issuer))
        {
            throw new HttpRequestException("The OpenID Connect endpoint is outside the configured HTTPS origins.");
        }

        return base.SendAsync(request, cancellationToken);
    }
}
