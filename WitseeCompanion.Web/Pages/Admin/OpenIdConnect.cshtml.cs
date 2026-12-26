using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using WitseeCompanion.Web.Accounts.Oidc;

namespace WitseeCompanion.Web.Pages.Admin;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class OpenIdConnectModel(
    OidcSettingsStore settings, OidcRuntime runtime, OidcHost host, UserManager<IdentityUser> users) : PageModel
{
    private const int PublicBaseUrlMaxLength = 512;

    [BindProperty]
    public ProviderInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    public OidcSettingsView Saved { get; private set; } = OidcSettingsView.Empty;
    public string? CallbackUrl => GetCallbackUrl(Input.PublicBaseUrl);
    public bool IsActive => Saved.Enabled && Saved.Revision is not null && Saved.Revision == runtime.ActiveRevision;
    public bool CanDisablePasswordLogin { get; private set; }
    public bool CanEditPasswordPolicy => IsActive && (CanDisablePasswordLogin || Saved.DisablePasswordLogin);
    public bool TestFailed { get; private set; }
    public bool PasswordRecoveryEnabled => host.AllowPasswordRecovery;

    public async Task OnGetAsync(bool testFailed, CancellationToken cancellationToken)
    {
        await LoadStatusAsync(cancellationToken);
        TestFailed = testFailed;
        if (!testFailed && TempData[OidcHost.TestedRevision] is string revision && IsActive && revision == Saved.Revision)
        {
            StatusMessage = "Connection successful. Your administrator account and sign-in settings are unchanged.";
        }

        Input = new ProviderInput
        {
            Enabled = Saved.Enabled,
            DisablePasswordLogin = Saved.DisablePasswordLogin,
            ProviderName = Saved.ProviderName,
            Issuer = Saved.Issuer,
            ClientId = Saved.ClientId,
            PublicBaseUrl = Saved.PublicBaseUrl ?? host.ConfiguredPublicBaseUrl ??
                $"{Request.Scheme}://{Request.Host.ToUriComponent()}"
        };
    }

    public JsonResult OnGetCallbackPreview(string? publicBaseUrl) =>
        new(new { callbackUrl = GetCallbackUrl(publicBaseUrl) });

    public async Task<IActionResult> OnPostTestAsync(CancellationToken cancellationToken)
    {
        var auth = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (auth.Properties?.GetString(OidcHost.ApplicationSession) is not { } sessionId ||
            users.GetUserId(User) is not { } userId || runtime.ActiveRevision is not { } revision ||
            !await settings.IsCurrentAsync(revision, cancellationToken))
        {
            return RedirectToPage(new { testFailed = true });
        }

        var attempt = OidcLinkSession.CreateAttempt(userId, sessionId, revision);
        attempt.Items[OidcHost.ConnectionTest] = "true";
        try
        {
            await HttpContext.ChallengeAsync(OidcHost.Scheme, attempt);
            return new EmptyResult();
        }
        catch (Exception exception) when (exception is OpenIdConnectProtocolException or HttpRequestException or InvalidOperationException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return RedirectToPage(new { testFailed = true });
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var error = await settings.SaveAsync(
                    Input.Enabled, Input.DisablePasswordLogin, Input.ProviderName, Input.Issuer, Input.ClientId,
                    Input.PublicBaseUrl, Input.ClientSecret, await GetSignedInProviderRevisionAsync(), cancellationToken);
                if (error is null)
                {
                    StatusMessage = "OpenID Connect settings saved.";
                    return RedirectToPage("/Admin/OpenIdConnect");
                }

                ModelState.AddModelError($"{nameof(Input)}.{error.Value.Field}", error.Value.Message);
            }
            catch (Exception exception) when (exception is CryptographicException or DbUpdateException)
            {
                ModelState.AddModelError(string.Empty, "Companion could not save the settings. Check the storage and key configuration.");
            }
        }

        await LoadStatusAsync(cancellationToken);
        return Page();
    }

    private async Task LoadStatusAsync(CancellationToken cancellationToken)
    {
        Saved = await settings.ReadAsync(cancellationToken);
        CanDisablePasswordLogin = IsActive && Saved.Revision == await GetSignedInProviderRevisionAsync();
    }

    private async Task<string?> GetSignedInProviderRevisionAsync()
    {
        var authentication = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        return authentication.Succeeded ? authentication.Properties?.GetString(OidcHost.SessionRevision) : null;
    }

    private string? GetCallbackUrl(string? publicBaseUrl)
    {
        if (publicBaseUrl is { Length: > PublicBaseUrlMaxLength })
        {
            return null;
        }

        return OidcHost.BuildCallbackUrl(
            string.IsNullOrWhiteSpace(publicBaseUrl) ? host.ConfiguredPublicBaseUrl : publicBaseUrl.Trim());
    }

    public sealed class ProviderInput
    {
        public bool Enabled { get; set; }
        public bool DisablePasswordLogin { get; set; }

        [StringLength(80)]
        [Display(Name = "Provider name")]
        public string? ProviderName { get; set; }

        [StringLength(512)]
        public string? Issuer { get; set; }

        [StringLength(256)]
        [Display(Name = "Client ID")]
        public string? ClientId { get; set; }

        [StringLength(PublicBaseUrlMaxLength)]
        [Display(Name = "Public base URL")]
        public string? PublicBaseUrl { get; set; }

        [StringLength(4096)]
        public string? ClientSecret { get; set; }
    }
}
