using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Accounts.Oidc;

namespace WitseeCompanion.Web.Pages.Admin;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class OpenIdConnectModel(OidcSettingsStore settings, OidcRuntime runtime, OidcHost host) : PageModel
{
    [BindProperty]
    public ProviderInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    public OidcSettingsView Saved { get; private set; } = new(false, null, null, null, false, null);
    public string? CallbackUrl => OidcHost.BuildCallbackUrl(
        string.IsNullOrWhiteSpace(Input.PublicBaseUrl) ? host.ConfiguredPublicBaseUrl : Input.PublicBaseUrl.Trim());
    public bool IsActive => Saved.Enabled && Saved.Revision is not null && Saved.Revision == runtime.ActiveRevision;
    public bool RestartPending => Saved.Revision != runtime.ActiveRevision && (Saved.Enabled || runtime.ActiveRevision is not null);

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Saved = await settings.ReadAsync(cancellationToken);
        Input = new ProviderInput
        {
            Enabled = Saved.Enabled,
            Issuer = Saved.Issuer,
            ClientId = Saved.ClientId,
            PublicBaseUrl = Saved.PublicBaseUrl ?? host.ConfiguredPublicBaseUrl ??
                $"{Request.Scheme}://{Request.Host.ToUriComponent()}"
        };
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var error = await settings.SaveAsync(
                    Input.Enabled, Input.Issuer, Input.ClientId, Input.PublicBaseUrl, Input.ClientSecret, cancellationToken);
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

        Saved = await settings.ReadAsync(cancellationToken);
        return Page();
    }

    public sealed class ProviderInput
    {
        public bool Enabled { get; set; }

        [StringLength(512)]
        public string? Issuer { get; set; }

        [StringLength(256)]
        [Display(Name = "Client ID")]
        public string? ClientId { get; set; }

        [StringLength(512)]
        [Display(Name = "Public base URL")]
        public string? PublicBaseUrl { get; set; }

        [StringLength(4096)]
        public string? ClientSecret { get; set; }
    }
}
