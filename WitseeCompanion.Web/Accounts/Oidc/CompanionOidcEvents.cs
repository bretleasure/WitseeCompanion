using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;

namespace WitseeCompanion.Web.Accounts.Oidc;

internal sealed class CompanionOidcEvents(
    OidcHost host, OidcRuntime runtime, OidcSettingsStore settings, OidcAccounts accounts,
    InitialSetup setup, SignInManager<IdentityUser> signIn, UserManager<IdentityUser> users) : OpenIdConnectEvents
{
    private const string FailedLogin = "/Account/Login?oidcError=true";

    public override async Task RedirectToIdentityProvider(RedirectContext context)
    {
        var provider = runtime.Active;
        if (provider is null || !host.IsTrustedEndpoint(context.ProtocolMessage.IssuerAddress, provider.Issuer) ||
            !await settings.IsCurrentAsync(provider.Revision, context.HttpContext.RequestAborted))
        {
            context.HandleResponse();
            context.Response.Redirect(FailedLogin);
            return;
        }

        context.ProtocolMessage.RedirectUri = provider.CallbackUrl;
    }

    public override Task MessageReceived(MessageReceivedContext context)
    {
        if (runtime.Active is null)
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
            !await settings.IsCurrentAsync(revision, context.HttpContext.RequestAborted))
        {
            context.HandleResponse();
            context.Response.Redirect(FailedLogin);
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
            context.Response.Redirect(FailedLogin);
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
        context.Response.Redirect(FailedLogin);
        return Task.CompletedTask;
    }
}
