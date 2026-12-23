using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Archive;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Sessions;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DeleteModel(SessionBrowser sessions, ArchiveDeletions deletions, UserManager<IdentityUser> users) : PageModel
{
    public SessionSummary? Session { get; private set; }
    public long? ThrowId { get; private set; }
    public string? ItemName { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] long id, [FromRoute] long? throwId, [FromQuery] string? sourceId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(sourceId))
        {
            return BadRequest();
        }

        if (throwId is { } throwKey)
        {
            var item = await sessions.FindThrowAsync(userId, sourceId, id, throwKey, includeVisualization: false, cancellationToken);
            if (item is null)
            {
                return NotFound();
            }

            Session = item.Session;
            ThrowId = throwKey;
            ItemName = item.Summary.ThrowNumber > 0 ? $"Throw #{item.Summary.ThrowNumber}" : $"Throw ID {throwKey}";
        }
        else
        {
            Session = await sessions.FindSummaryAsync(userId, sourceId, id, cancellationToken);
            if (Session is null)
            {
                return NotFound();
            }

            ItemName = Session.Name;
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] long id, [FromRoute] long? throwId, [FromQuery] string? sourceId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(sourceId))
        {
            return BadRequest();
        }

        if (!await deletions.DeleteAsync(userId, sourceId, id, throwId, cancellationToken))
        {
            return NotFound();
        }

        StatusMessage = throwId.HasValue ? "Throw deleted from Companion." : "Session deleted from Companion.";
        if (throwId.HasValue && await sessions.FindSummaryAsync(userId, sourceId, id, cancellationToken) is not null)
        {
            return RedirectToPage("/Sessions/Details", new { id, sourceId });
        }

        return RedirectToPage("/Index");
    }
}
