using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Measurements;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Sessions;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ThrowDetailsModel(
    SessionBrowser sessions, MeasurementPreferences measurements, UserManager<IdentityUser> users) : PageModel
{
    public UnitSystem Units { get; private set; }
    public SessionSummary? Session { get; private set; }
    public ThrowDto? Throw { get; private set; }
    public SessionReadIssue? Issue { get; private set; }

    public async Task<IActionResult> OnGetAsync(long id, long throwId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var result = await sessions.FindAsync(userId, id, cancellationToken);
        Issue = result.Issue;
        if (result.Value is not { } overview)
        {
            return Issue == SessionReadIssue.NotFound ? NotFound() : Page();
        }

        Session = overview.Summary;
        Throw = overview.Throws.FirstOrDefault(item => item.Id == throwId);
        if (Throw is null)
        {
            return NotFound();
        }

        Units = await measurements.ReadAsync(userId, cancellationToken);
        return Page();
    }
}
