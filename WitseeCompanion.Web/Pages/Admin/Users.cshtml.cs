using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Accounts;

namespace WitseeCompanion.Web.Pages.Admin;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class UsersModel(AccountAdministration accounts, UserManager<IdentityUser> users) : PageModel
{
    [TempData]
    public string? StatusMessage { get; set; }

    public IReadOnlyList<ManagedAccount> Accounts { get; private set; } = [];
    public string? CurrentUserId => users.GetUserId(User);

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Accounts = await accounts.ListAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostRoleAsync(
        [FromForm] string? userId, [FromForm] bool? administrator, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(userId) || administrator is null)
        {
            return BadRequest();
        }

        var change = administrator.Value ? AccountChange.MakeAdmin : AccountChange.MakeUser;
        var result = await accounts.ApplyAsync(User, userId, change, cancellationToken);
        if (result == AccountChangeResult.NotFound)
        {
            return NotFound();
        }

        if (result == AccountChangeResult.Forbidden)
        {
            return Forbid();
        }

        if (result == AccountChangeResult.Changed)
        {
            if (userId == CurrentUserId)
            {
                return RedirectToPage("/Account/Login");
            }

            StatusMessage = "Role updated. The user will need to sign in again.";
            return RedirectToPage();
        }

        if (result == AccountChangeResult.Unchanged)
        {
            return RedirectToPage();
        }

        ModelState.AddModelError(string.Empty, AccountAdministration.ErrorMessage(result));
        await OnGetAsync(cancellationToken);
        return Page();
    }
}
