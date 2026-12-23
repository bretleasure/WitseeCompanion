using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Accounts;

namespace WitseeCompanion.Web.Pages.Admin;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class RemoveUserModel(AccountAdministration accounts, UserManager<IdentityUser> users) : PageModel
{
    public ManagedAccount? Account { get; private set; }
    public bool DeleteAccount { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(
        [FromRoute] string userId, [FromRoute] string operation, CancellationToken cancellationToken)
    {
        if (operation is not ("clear-data" or "delete"))
        {
            return NotFound();
        }

        DeleteAccount = operation == "delete";
        Account = await accounts.FindAsync(userId, cancellationToken);
        return Account is null ? NotFound() : Page();
    }

    public async Task<IActionResult> OnPostAsync(
        [FromRoute] string userId, [FromRoute] string operation, CancellationToken cancellationToken)
    {
        if (operation is not ("clear-data" or "delete"))
        {
            return NotFound();
        }

        var delete = operation == "delete";
        var result = await accounts.ApplyAsync(User, userId, delete ? AccountChange.Delete : AccountChange.ClearData,
            cancellationToken);
        if (result == AccountChangeResult.NotFound)
        {
            return NotFound();
        }

        if (result == AccountChangeResult.Forbidden)
        {
            return Forbid();
        }

        if (result != AccountChangeResult.Changed)
        {
            ModelState.AddModelError(string.Empty, AccountAdministration.ErrorMessage(result));
            return await OnGetAsync(userId, operation, cancellationToken);
        }

        if (delete && userId == users.GetUserId(User))
        {
            return RedirectToPage("/Account/Login");
        }

        StatusMessage = delete ? "User deleted from Companion." : "User data cleared from Companion.";
        return RedirectToPage("/Admin/Users");
    }
}
