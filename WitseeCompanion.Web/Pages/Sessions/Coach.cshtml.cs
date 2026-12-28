using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Coach;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Sessions;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class CoachModel(CoachPreferences preferences, CoachPreparation preparation, SessionBrowser sessions,
    SessionCoachText text, UserManager<IdentityUser> users, CoachConnections connections) : PageModel
{
    public CoachOptions Options { get; private set; } = new();
    public PreparedCoachReview? Review { get; private set; }
    public SessionSummary Session { get; private set; } = null!;
    public string? OriginalFeedback { get; private set; }

    public async Task<IActionResult> OnGetAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        await LoadReviewAsync(id, sourceId, cancellationToken) ?? Page();

    public async Task<IActionResult> OnGetMessageAsync(long id, string? sourceId, CancellationToken cancellationToken)
    {
        if (await LoadReviewAsync(id, sourceId, cancellationToken) is { } error)
        {
            return error;
        }

        return Review?.Message is { } message
            ? new JsonResult(new { message, chatUrl = Options.ChatShortcut?.Url })
            : NotFound();
    }

    private async Task<IActionResult?> LoadReviewAsync(long id, string? sourceId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(sourceId))
        {
            return NotFound();
        }

        Options = await preferences.ReadAsync(userId, cancellationToken);
        if (!Options.Enabled || await connections.UsesConnectedAsync(userId, cancellationToken))
        {
            return NotFound();
        }

        Review = await preparation.PrepareAsync(userId, sourceId, id, Options, cancellationToken);
        if (Review is null)
        {
            return NotFound();
        }

        Session = Review.Session;
        return null;
    }

    public async Task<IActionResult> OnGetOriginalFeedbackAsync(long id, string? sourceId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(sourceId) || !await preferences.IsEnabledAsync(userId, cancellationToken) ||
            await sessions.FindSummaryAsync(userId, sourceId, id, cancellationToken) is not { } session)
        {
            return NotFound();
        }

        var content = await text.ReadAsync(userId, sourceId, id, cancellationToken);
        if (content.Review is not { } review)
        {
            return NotFound();
        }

        Session = session;
        OriginalFeedback = review.Markdown;
        return Page();
    }

    public IActionResult OnPost() => NotFound();
}
