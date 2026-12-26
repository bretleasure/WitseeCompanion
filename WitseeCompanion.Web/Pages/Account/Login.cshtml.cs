using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using WitseeCompanion.Web.Accounts;
using WitseeCompanion.Web.Accounts.Oidc;

namespace WitseeCompanion.Web.Pages.Account;

[AllowAnonymous]
[EnableRateLimiting(AccountAccess.SubmissionPolicy)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class LoginModel(
    InitialSetup setup, SignInManager<IdentityUser> signIn, OidcRuntime oidc, OidcSettingsStore oidcSettings,
    OidcHost oidcHost) : PageModel
{
    [BindProperty]
    public LoginInput Input { get; set; } = new();

    public string? ReturnUrl { get; private set; }
    public string? ProviderName { get; private set; }
    public bool PasswordLoginAllowed { get; private set; } = true;
    public bool OidcError { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? returnUrl, bool oidcError, CancellationToken cancellationToken)
    {
        if (!await setup.IsCompleteAsync(cancellationToken))
        {
            return RedirectToPage("/Setup");
        }

        ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectAfterLogin();
        }

        OidcError = oidcError;
        await LoadSignInOptionsAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl, CancellationToken cancellationToken)
    {
        if (!await setup.IsCompleteAsync(cancellationToken))
        {
            return RedirectToPage("/Setup");
        }

        ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        await LoadSignInOptionsAsync(cancellationToken);
        if (!PasswordLoginAllowed)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var result = await signIn.PasswordSignInAsync(
            Input.UserName.Trim(), Input.Password, isPersistent: false, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            return RedirectAfterLogin();
        }

        ModelState.AddModelError(string.Empty, "Sign-in failed. Check your username and password or try again in a few minutes.");
        return Page();
    }

    public async Task<IActionResult> OnPostOidcAsync(string? returnUrl, CancellationToken cancellationToken)
    {
        if (!await setup.IsCompleteAsync(cancellationToken))
        {
            return RedirectToPage("/Setup");
        }

        ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectAfterLogin();
        }

        var revision = oidc.ActiveRevision;
        if (revision is null || !await oidc.CanSignInAsync(oidcSettings, cancellationToken))
        {
            return RedirectToPage("/Account/Login", new { returnUrl = ReturnUrl, oidcError = true });
        }

        var properties = new AuthenticationProperties { RedirectUri = ReturnUrl ?? Url.Page("/Index") };
        properties.Items[OidcHost.ChallengeRevision] = revision;
        try
        {
            await HttpContext.ChallengeAsync(OidcHost.Scheme, properties);
            return new EmptyResult();
        }
        catch (Exception exception) when (exception is OpenIdConnectProtocolException or HttpRequestException or InvalidOperationException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return RedirectToPage("/Account/Login", new { returnUrl = ReturnUrl, oidcError = true });
        }
    }

    private async Task LoadSignInOptionsAsync(CancellationToken cancellationToken)
    {
        var saved = await oidcSettings.ReadAsync(cancellationToken);
        PasswordLoginAllowed = oidcHost.AllowPasswordRecovery || !saved.Enabled || !saved.DisablePasswordLogin;
        if (saved.Enabled && saved.Revision is not null && saved.Revision == oidc.ActiveRevision)
        {
            ProviderName = saved.ProviderName ?? OidcSettingsView.DefaultProviderName;
        }
    }

    private IActionResult RedirectAfterLogin()
    {
        return ReturnUrl is null ? RedirectToPage("/Index") : LocalRedirect(ReturnUrl);
    }

    public sealed class LoginInput
    {
        [Required]
        [Display(Name = "Username")]
        [StringLength(256)]
        public string UserName { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        [StringLength(128)]
        public string Password { get; set; } = string.Empty;
    }
}
