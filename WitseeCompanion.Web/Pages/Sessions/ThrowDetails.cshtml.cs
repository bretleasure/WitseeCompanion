using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Measurements;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Sessions;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ThrowDetailsModel(
    SessionBrowser sessions, MeasurementPreferences measurements, UserManager<IdentityUser> users) : PageModel
{
    public UnitSystem Units { get; private set; }
    public ThrowOverview? Details { get; private set; }
    public ThrowTrajectory? Trajectory { get; private set; }
    public SessionReadIssue? Issue { get; private set; }

    public async Task<IActionResult> OnGetAsync(long id, long throwId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var result = await sessions.FindThrowAsync(userId, id, throwId, cancellationToken);
        Issue = result.Issue;
        Details = result.Value;
        if (Details is null)
        {
            return Issue == SessionReadIssue.NotFound ? NotFound() : Page();
        }

        Units = await measurements.ReadAsync(userId, cancellationToken);
        Trajectory = ThrowTrajectory.Create(Details, Units);
        return Page();
    }
}
