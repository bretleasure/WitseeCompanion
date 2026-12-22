using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using WitseeCompanion.Web.Accounts;

namespace WitseeCompanion.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting(AccountAccess.SubmissionPolicy)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SetupModel(InitialSetup setup, IConfiguration configuration) : PageModel
{
    private string? SetupSecret => configuration["Setup:Secret"];

    public bool CanSetUp => !string.IsNullOrWhiteSpace(SetupSecret);

    [BindProperty]
    public SetupInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        return await setup.IsCompleteAsync(cancellationToken) ? RedirectToPage("/Account/Login") : Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (await setup.IsCompleteAsync(cancellationToken))
        {
            return RedirectToPage("/Account/Login");
        }

        var secret = SetupSecret;
        if (string.IsNullOrWhiteSpace(secret) || !ModelState.IsValid)
        {
            return Page();
        }

        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        var submitted = SHA256.HashData(Encoding.UTF8.GetBytes(Input.Secret));
        if (!CryptographicOperations.FixedTimeEquals(expected, submitted))
        {
            ModelState.AddModelError("Input.Secret", "The setup secret is incorrect.");
            return Page();
        }

        var result = await setup.CreateAdministratorAsync(Input.UserName.Trim(), Input.Password, cancellationToken);
        if (result.Succeeded)
        {
            return RedirectToPage("/Account/Login");
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return Page();
    }

    public sealed class SetupInput
    {
        [Required]
        [Display(Name = "Setup secret")]
        [DataType(DataType.Password)]
        public string Secret { get; set; } = string.Empty;

        [Required]
        [Display(Name = "Username")]
        [StringLength(256)]
        public string UserName { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        [StringLength(128, MinimumLength = AccountAccess.MinimumPasswordLength)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [Display(Name = "Confirm password")]
        [DataType(DataType.Password)]
        [Compare(nameof(Password))]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
