using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Measurements;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class IndexModel(
    SessionBrowser sessions, MeasurementPreferences measurements, UserManager<IdentityUser> users) : PageModel
{
    public IReadOnlyList<SessionSummary> Sessions { get; private set; } = [];
    public bool PartialHistory { get; private set; }
    public SessionReadIssue? Issue { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var result = await sessions.ListAsync(userId, cancellationToken);
        Sessions = result.Value?.Sessions ?? [];
        PartialHistory = result.Value?.Partial == true;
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
        if (result.Value is not { } dashboard)
        {
            return Partial("_SessionIssue", result.Issue ?? SessionReadIssue.Unavailable);
        }

        var units = await measurements.ReadAsync(userId, cancellationToken);
        return Partial("_BaselineDashboard", dashboard with { Units = units });
    }
}
