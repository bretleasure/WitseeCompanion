using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using WitseeCompanion.Web.Accounts;

namespace WitseeCompanion.Web.Pages.Account;

[AllowAnonymous]
[EnableRateLimiting(AccountAccess.SubmissionPolicy)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class LoginModel(InitialSetup setup, SignInManager<IdentityUser> signIn) : PageModel
{
    [BindProperty]
    public LoginInput Input { get; set; } = new();

    public string? ReturnUrl { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? returnUrl, CancellationToken cancellationToken)
    {
        if (!await setup.IsCompleteAsync(cancellationToken))
        {
            return RedirectToPage("/Setup");
        }

        ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        return User.Identity?.IsAuthenticated == true ? RedirectAfterLogin() : Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl, CancellationToken cancellationToken)
    {
        if (!await setup.IsCompleteAsync(cancellationToken))
        {
            return RedirectToPage("/Setup");
        }

        ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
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
