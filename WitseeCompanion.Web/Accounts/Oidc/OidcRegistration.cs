using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace WitseeCompanion.Web.Accounts.Oidc;

internal static class OidcRegistration
{
    // A request may still hold the previous handler options while settings are being reloaded.
    internal sealed class ProviderConfiguration(string address, ActiveOidcSettings provider, HttpClient client)
        : ConfigurationManager<OpenIdConnectConfiguration>(address, new OidcConfigurationRetriever(provider.Issuer),
            new HttpDocumentRetriever(client) { RequireHttps = true })
    {
        internal string Revision { get; } = provider.Revision;
    }

    public static void AddCompanionOidc(this IServiceCollection services)
    {
        services.AddSingleton<OidcHost>();
        services.AddSingleton<OidcRuntime>();
        services.AddScoped<OidcSettingsStore>();
        services.AddScoped<OidcAccounts>();
        services.AddScoped<OidcLinkSession>();
        services.AddScoped<CompanionOidcEvents>();
        services.AddTransient<OidcBackchannelHandler>();
        services.AddHttpClient(OidcHost.Backchannel, client => client.Timeout = TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .AddHttpMessageHandler<OidcBackchannelHandler>()
            .RemoveAllLoggers();

        services.AddAuthentication().AddOpenIdConnect(OidcHost.Scheme, options =>
        {
            options.SignInScheme = IdentityConstants.ExternalScheme;
            options.CallbackPath = OidcHost.CallbackPath;
            options.RemoteSignOutPath = PathString.Empty;
            options.SignedOutCallbackPath = PathString.Empty;
            options.ResponseType = OpenIdConnectResponseType.Code;
            options.UsePkce = true;
            options.RequireHttpsMetadata = true;
            options.SaveTokens = false;
            options.GetClaimsFromUserInfoEndpoint = false;
            options.MapInboundClaims = false;
            options.ClaimActions.Clear();
            options.Scope.Clear();
            options.Scope.Add("openid");
            options.Scope.Add("profile");
            options.EventsType = typeof(CompanionOidcEvents);
        });

        services.AddOptions<OpenIdConnectOptions>(OidcHost.Scheme)
            .Configure<OidcRuntime, IHttpClientFactory>((options, runtime, clients) =>
            {
                if (runtime.Active is not { } provider)
                {
                    // The remote handler is registered before database settings are loaded.
                    options.ClientId = "disabled";
                    options.Configuration = new OpenIdConnectConfiguration();
                    return;
                }

                options.ClientId = provider.ClientId;
                options.ClientSecret = provider.ClientSecret;
                options.MetadataAddress = provider.Issuer.TrimEnd('/') + "/.well-known/openid-configuration";
                options.Backchannel = clients.CreateClient(OidcHost.Backchannel);
                options.ConfigurationManager = new ProviderConfiguration(options.MetadataAddress, provider, options.Backchannel);
                options.TokenValidationParameters.ValidateIssuer = true;
                options.TokenValidationParameters.ValidateAudience = true;
                options.TokenValidationParameters.ValidateLifetime = true;
                options.TokenValidationParameters.RequireSignedTokens = true;
                options.TokenValidationParameters.ValidateIssuerSigningKey = true;
                options.TokenValidationParameters.IssuerValidator = (issuer, _, _) =>
                    string.Equals(issuer, provider.Issuer, StringComparison.Ordinal)
                        ? issuer
                        : throw new SecurityTokenInvalidIssuerException("Unexpected OpenID Connect token issuer.");
            });
    }

    public static async Task ValidateApplicationCookieAsync(CookieValidatePrincipalContext context)
    {
        if (context.Properties.Items.TryGetValue(OidcHost.SessionRevision, out var revision))
        {
            var services = context.HttpContext.RequestServices;
            var runtime = services.GetRequiredService<OidcRuntime>();
            var settings = services.GetRequiredService<OidcSettingsStore>();
            if (revision is null || revision != runtime.ActiveRevision ||
                !context.Properties.Items.TryGetValue(OidcHost.SessionDeadline, out var expiration) ||
                !long.TryParse(expiration, NumberStyles.None, CultureInfo.InvariantCulture, out var deadline) ||
                DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= deadline ||
                !await settings.IsCurrentAsync(revision, context.HttpContext.RequestAborted))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }
        }

        var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<IdentityUser>>();
        if (await signIn.ValidateSecurityStampAsync(context.Principal) is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        await SecurityStampValidator.ValidatePrincipalAsync(context);
    }
}
