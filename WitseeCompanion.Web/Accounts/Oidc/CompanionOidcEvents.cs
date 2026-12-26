using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace WitseeCompanion.Web.Accounts.Oidc;

internal sealed class CompanionOidcEvents(
    OidcHost host, OidcRuntime runtime, OidcSettingsStore settings, OidcAccounts accounts, OidcLinkSession link,
    ITempDataDictionaryFactory tempData, InitialSetup setup, SignInManager<IdentityUser> signIn, UserManager<IdentityUser> users) : OpenIdConnectEvents
{
    private const string FailedLogin = "/Account/Login?oidcError=true";

    public override async Task RedirectToIdentityProvider(RedirectContext context)
    {
        var provider = runtime.Active;
        if (provider is null || context.Properties.GetString(OidcHost.ChallengeRevision) != provider.Revision ||
            context.Options.ConfigurationManager is not OidcRegistration.ProviderConfiguration configuration ||
            configuration.Revision != provider.Revision ||
            !host.IsTrustedEndpoint(context.ProtocolMessage.IssuerAddress, provider.Issuer) ||
            !await settings.IsCurrentAsync(provider.Revision, context.HttpContext.RequestAborted))
        {
            context.HandleResponse();
            context.Response.Redirect(FailurePage(context.Properties));
            return;
        }

        context.ProtocolMessage.RedirectUri = provider.CallbackUrl;
        if (OidcLinkSession.IsAdminAttempt(context.Properties))
        {
            // A top-level GET includes the existing SameSite=Lax application cookie.
            context.ProtocolMessage.ResponseMode = OpenIdConnectResponseMode.Query;
        }
    }

    public override Task MessageReceived(MessageReceivedContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (context.Options.ConfigurationManager is not OidcRegistration.ProviderConfiguration configuration ||
            configuration.Revision != runtime.ActiveRevision)
        {
            context.HandleResponse();
            context.Response.Redirect(FailedLogin);
        }

        return Task.CompletedTask;
    }

    public override async Task AuthorizationCodeReceived(AuthorizationCodeReceivedContext context)
    {
        // The middleware has verified state and correlation before reaching the code exchange.
        if (context.Properties is null || !context.Properties.Items.TryGetValue(OidcHost.ChallengeRevision, out var revision) ||
            revision is null || revision != runtime.ActiveRevision ||
            !await settings.IsCurrentAsync(revision, context.HttpContext.RequestAborted) ||
            (OidcLinkSession.IsAdminAttempt(context.Properties) &&
                await link.ValidateAsync(context.HttpContext, context.Properties, context.HttpContext.RequestAborted) is null))
        {
            context.HandleResponse();
            context.Response.Redirect(FailurePage(context.Properties));
        }
    }

    public override async Task TicketReceived(TicketReceivedContext context)
    {
        // Only ASP.NET Core Identity should issue the application's sign-in cookie.
        context.HandleResponse();
        var cancellationToken = context.HttpContext.RequestAborted;
        var provider = runtime.Active;
        var claims = context.Principal;
        var subject = claims?.FindFirst("sub")?.Value;
        if (provider is null || claims?.FindFirst("iss")?.Value != provider.Issuer ||
            subject is not { Length: > 0 and <= 255 } || string.IsNullOrWhiteSpace(subject) ||
            context.Properties is not { } properties ||
            !properties.Items.TryGetValue(OidcHost.ChallengeRevision, out var revision) || revision != provider.Revision ||
            !await setup.IsCompleteAsync(cancellationToken))
        {
            context.Response.Redirect(FailurePage(context.Properties));
            return;
        }

        if (OidcLinkSession.IsAdminAttempt(properties))
        {
            if (await link.ValidateAsync(context.HttpContext, properties, cancellationToken) is null)
            {
                context.Response.Redirect(FailurePage(properties));
                return;
            }

            if (properties.Items.ContainsKey(OidcHost.ConnectionTest))
            {
                var result = tempData.GetTempData(context.HttpContext);
                result[OidcHost.TestedRevision] = revision;
                result.Save();
                context.Response.Redirect(OidcHost.SettingsPage);
                return;
            }

            var pending = new AuthenticationProperties
            {
                ExpiresUtc = properties.ExpiresUtc,
                AllowRefresh = false
            };
            pending.Items[OidcLinkSession.UserId] = properties.Items[OidcLinkSession.UserId];
            pending.Items[OidcLinkSession.SessionId] = properties.Items[OidcLinkSession.SessionId];
            pending.Items[OidcHost.ChallengeRevision] = revision;
            pending.Items[OidcLinkSession.Confirmation] = Guid.NewGuid().ToString("N");

            var name = claims.FindFirst("preferred_username")?.Value;
            var identity = new ClaimsIdentity(OidcHost.Scheme);
            identity.AddClaim(new Claim("sub", subject));
            if (!string.IsNullOrWhiteSpace(name))
            {
                identity.AddClaim(new Claim("preferred_username", name[..Math.Min(name.Length, 200)]));
            }

            await context.HttpContext.SignInAsync(IdentityConstants.ExternalScheme, new ClaimsPrincipal(identity), pending);
            context.Response.Redirect(OidcHost.LinkPage);
            return;
        }

        var user = await accounts.FindOrCreateAsync(provider, subject, claims.FindFirst("preferred_username")?.Value,
            cancellationToken);
        if (user is null || !await signIn.CanSignInAsync(user) || await users.IsLockedOutAsync(user))
        {
            context.Response.Redirect(FailedLogin);
            return;
        }

        var deadline = DateTimeOffset.UtcNow.AddHours(8);
        var session = new AuthenticationProperties
        {
            ExpiresUtc = deadline,
            AllowRefresh = false,
            IsPersistent = false
        };
        session.Items[OidcHost.SessionRevision] = provider.Revision;
        session.Items[OidcHost.SessionDeadline] = deadline.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        await signIn.SignInAsync(user, session, OidcHost.Scheme);
        context.Response.Redirect(context.ReturnUri ?? "/");
    }

    public override Task RemoteFailure(RemoteFailureContext context)
    {
        context.HandleResponse();
        context.Response.Redirect(FailurePage(context.Properties));
        return Task.CompletedTask;
    }

    private static string FailurePage(AuthenticationProperties? properties)
    {
        if (properties?.Items.ContainsKey(OidcHost.ConnectionTest) == true)
        {
            return OidcHost.SettingsPage + "?testFailed=true";
        }

        return OidcLinkSession.IsAdminAttempt(properties) ? OidcHost.LinkPage + "?failed=true" : FailedLogin;
    }
}
