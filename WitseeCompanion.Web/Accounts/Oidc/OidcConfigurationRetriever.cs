using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace WitseeCompanion.Web.Accounts.Oidc;

internal sealed class OidcConfigurationRetriever(string issuer) : IConfigurationRetriever<OpenIdConnectConfiguration>
{
    public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(
        string address, IDocumentRetriever retriever, CancellationToken cancellationToken)
    {
        var configuration = await OpenIdConnectConfigurationRetriever.GetAsync(address, retriever, cancellationToken);
        if (!string.Equals(configuration.Issuer, issuer, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("OpenID Connect discovery returned an unexpected issuer.");
        }

        return configuration;
    }
}
