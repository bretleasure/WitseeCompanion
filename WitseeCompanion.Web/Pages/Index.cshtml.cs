using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class IndexModel(SessionBrowser sessions, UserManager<IdentityUser> users) : PageModel
{
    public IReadOnlyList<SessionSummary> Sessions { get; private set; } = [];
    public SessionReadIssue? Issue { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var result = await sessions.ListAsync(userId, cancellationToken);
        Sessions = result.Value ?? [];
        Issue = result.Issue;
        return Page();
    }

    public async Task<IActionResult> OnGetBaselineAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var result = await sessions.ReadBaselineAsync(userId, cancellationToken);
        return result.Value is { } dashboard
            ? Partial("_BaselineDashboard", dashboard)
            : Partial("_SessionIssue", result.Issue ?? SessionReadIssue.Unavailable);
    }
}
