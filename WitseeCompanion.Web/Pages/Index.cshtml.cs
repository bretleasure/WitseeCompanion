using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Accounts;
using WitseeCompanion.Web.Measurements;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class IndexModel(
    SessionBrowser sessions, MeasurementPreferences measurements, WitseeCredentialService credentials,
    UserManager<IdentityUser> users) : PageModel
{
    public IReadOnlyList<SessionSummary> Sessions { get; private set; } = [];
    public IReadOnlyList<SessionCardMetric> CardMetrics => SessionCardStats.DefaultMetrics;
    public bool HasConnection { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        Sessions = await sessions.ListAsync(userId, cancellationToken);
        HasConnection = await credentials.HasTokenAsync(userId, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnGetBaselineAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var dashboard = await sessions.ReadBaselineAsync(userId, cancellationToken);
        var units = await measurements.ReadAsync(userId, cancellationToken);
        return Partial("_BaselineDashboard", dashboard with { Units = units });
    }
}
