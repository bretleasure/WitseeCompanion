using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using WitseeCompanion.Web.Accounts;
using WitseeCompanion.Web.Accounts.Oidc;

namespace WitseeCompanion.Web.Pages.Admin;

[EnableRateLimiting(AccountAccess.SubmissionPolicy)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class LinkOpenIdConnectModel(
    OidcRuntime runtime, OidcSettingsStore settings, OidcAccounts accounts, SignInManager<IdentityUser> signIn,
    UserManager<IdentityUser> users, OidcLinkSession link) : PageModel
{
    [TempData]
    public string? StatusMessage { get; set; }

    public bool CanStart { get; private set; }
    public bool AlreadyLinked { get; private set; }
    public bool RequiresLocalSignIn { get; private set; }
    public string? ProviderAccount { get; private set; }
    public string? ProviderSubject { get; private set; }
    public string? ConfirmationId { get; private set; }

    public async Task OnGetAsync(bool failed, CancellationToken cancellationToken)
    {
        if (failed)
        {
            ModelState.AddModelError(string.Empty, "The provider could not verify this link. Start the link again.");
        }
        else
        {
            var pending = await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
            if (pending.Succeeded && await link.ValidateAsync(HttpContext, pending.Properties, cancellationToken) is not null)
            {
                ProviderSubject = pending.Principal?.FindFirst("sub")?.Value;
                ProviderAccount = pending.Principal?.FindFirst("preferred_username")?.Value;
                ConfirmationId = pending.Properties?.GetString(OidcLinkSession.Confirmation);
            }
        }

        await LoadStatusAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostStartAsync(
        [Required, StringLength(128)] string? password, CancellationToken cancellationToken)
    {
        await LoadStatusAsync(cancellationToken);
        if (!ModelState.IsValid || password is null || !CanStart || runtime.ActiveRevision is not { } revision)
        {
            return Page();
        }

        var administrator = await users.GetUserAsync(User);
        if (administrator is null ||
            !(await signIn.CheckPasswordSignInAsync(administrator, password, lockoutOnFailure: true)).Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Password verification failed. Check the password or try again in a few minutes.");
            return Page();
        }

        var auth = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var sessionId = auth.Properties?.GetString(OidcHost.ApplicationSession);
        if (sessionId is null || auth.Properties?.GetString(OidcHost.SessionRevision) is not null)
        {
            return RedirectToPage();
        }

        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        var attempt = new AuthenticationProperties
        {
            RedirectUri = Url.Page("/Admin/LinkOpenIdConnect"),
            ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(5)
        };
        attempt.Items[OidcLinkSession.UserId] = administrator.Id;
        attempt.Items[OidcLinkSession.SessionId] = sessionId;
        attempt.Items[OidcHost.ChallengeRevision] = revision;

        try
        {
            await HttpContext.ChallengeAsync(OidcHost.Scheme, attempt);
            return new EmptyResult();
        }
        catch (OpenIdConnectProtocolException)
        {
            ModelState.AddModelError(string.Empty,
                "The provider rejected the sign-in request. Check that the callback URL shown in OpenID Connect settings is registered for this client.");
            return Page();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return RedirectToPage(new { failed = true });
        }
    }

    public async Task<IActionResult> OnPostConfirmAsync(string? confirmationId, CancellationToken cancellationToken)
    {
        var pending = await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
        if (!pending.Succeeded || confirmationId is null ||
            confirmationId != pending.Properties?.GetString(OidcLinkSession.Confirmation))
        {
            return RedirectToPage(new { failed = true });
        }

        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        var administrator = await link.ValidateAsync(HttpContext, pending.Properties, cancellationToken);
        var subject = pending.Principal?.FindFirst("sub")?.Value;
        if (administrator is null || runtime.Active is not { } provider || subject is null ||
            !await accounts.LinkAsync(provider, administrator, subject, cancellationToken))
        {
            StatusMessage = "The link could not be saved. Verify that this provider account is available and start again.";
            return RedirectToPage();
        }

        StatusMessage = "Account linked. Sign out and sign in with your provider to verify administrator access.";
        return RedirectToPage();
    }

    private async Task LoadStatusAsync(CancellationToken cancellationToken)
    {
        if (runtime.Active is not { } provider || !await settings.IsCurrentAsync(provider.Revision, cancellationToken) ||
            users.GetUserId(User) is not { } userId)
        {
            return;
        }

        AlreadyLinked = await accounts.HasLinkAsync(provider.Issuer, userId, cancellationToken);
        var auth = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        RequiresLocalSignIn = auth.Properties?.GetString(OidcHost.ApplicationSession) is null ||
            auth.Properties?.GetString(OidcHost.SessionRevision) is not null;
        CanStart = !AlreadyLinked && !RequiresLocalSignIn;
    }
}
