using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Coach;

namespace WitseeCompanion.Web.Pages.Settings;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class CoachModel(CoachPreferences preferences, UserManager<IdentityUser> users) : PageModel
{
    [BindProperty]
    public CoachOptions Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        Input = await preferences.ReadAsync(userId, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        await preferences.SaveAsync(userId, Input, cancellationToken);
        StatusMessage = "AI Coach defaults saved.";
        return RedirectToPage();
    }

    public IActionResult OnPostRestorePrompt()
    {
        if (users.GetUserId(User) is null)
        {
            return Unauthorized();
        }

        Input.CustomPrompt = CoachPrompt.Default;
        ModelState.Remove("Input.CustomPrompt");
        return Page();
    }
}
