using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Coach;
using WitseeCompanion.Web.Data;
using WitseeCompanion.Web.Measurements;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Sessions;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DetailsModel(
    SessionBrowser sessions, BallAppearanceStore appearance, ThrowColumnPreferences preferences,
    BaselinePreferences baselinePreferences, MeasurementPreferences measurements,
    UserManager<IdentityUser> users, CoachPreferences coachPreferences, SessionCoachText coachText,
    CoachConnections coachConnections, CoachEndpoints coachEndpoints, CoachGeneration coachGeneration) : PageModel
{
    public SessionCoachContent? CoachContent { get; private set; }
    public bool ConnectedCoach { get; private set; }
    public Guid? CoachConnectionVersion { get; private set; }
    public string? CoachProviderLabel { get; private set; }
    private string? EditingCoachText { get; set; }
    private CoachTextDraft? EditDraft { get; set; }
    [TempData]
    public string? CoachAnalysisError { get; set; }
    [TempData]
    public string? CoachAnalysisStatus { get; set; }
    public SessionOverview? Overview { get; private set; }
    private HashSet<BallKey> PhotoKeys { get; set; } = [];
    public UnitSystem Units { get; private set; }
    public bool IncludeInBaseline { get; private set; } = true;
    public IReadOnlyList<ThrowColumn> Columns { get; private set; } = ThrowColumns.Defaults;
    public IEnumerable<ThrowColumn> ColumnOptions =>
        Columns.Concat(ThrowColumns.Available.Except(Columns));

    public string? GetBallPhotoUrl(BallKey? key) =>
        Overview is { } overview && key is { } photoKey && PhotoKeys.Contains(photoKey)
            ? Url.Page("/Sessions/BallPhoto", new { kind = photoKey.Kind, ballId = photoKey.Id, sourceId = overview.Summary.SourceId })
            : null;

    public (string Url, string Name)? GetThrowBallPhoto(ThrowDto item, string fallbackName)
    {
        if (Overview is not { } overview || BallKey.FromThrow(item, overview.LibraryKeysByCatalogId) is not { } key ||
            GetBallPhotoUrl(key) is not { } url)
        {
            return null;
        }

        var name = string.IsNullOrWhiteSpace(item.UserBallName)
            ? overview.Balls.FirstOrDefault(ball => ball.Key == key)?.Name ?? fallbackName
            : item.UserBallName;
        return (url, name);
    }

    public async Task<IActionResult> OnGetAsync(long id, string? sourceId, string? edit, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await LoadAsync(userId, sourceId, id, cancellationToken);
        if (Overview is not { } overview)
        {
            return NotFound();
        }

        await LoadDisplayPreferencesAsync(userId, overview.Summary, cancellationToken);
        if ((edit == "notes" && CoachContent is not null) || (edit == "feedback" && CoachContent?.Review is not null))
        {
            EditingCoachText = edit;
        }

        return Page();
    }

    public CoachInlineEditor NotesEditor(SessionSummary session) =>
        CreateEditor(session, isFeedback: false, CoachContent?.Note?.Text, CoachContent?.Note?.Version);

    public CoachFeedbackPanel FeedbackPanel(SessionSummary session, CoachReview? review) =>
        new(review, CreateEditor(session, isFeedback: true, review?.Markdown, review?.Version));

    private CoachInlineEditor CreateEditor(SessionSummary session, bool isFeedback, string? text, Guid? version)
    {
        var editing = EditingCoachText == (isFeedback ? "feedback" : "notes");
        return new(session.Id, session.SourceId, isFeedback, text, version, editing, editing ? EditDraft : null);
    }

    public Task<IActionResult> OnGetBallPreviewAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        ReadPreviewAsync(id, sourceId, includeStats: false, cancellationToken);

    public Task<IActionResult> OnGetCardPreviewAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        ReadPreviewAsync(id, sourceId, includeStats: true, cancellationToken);

    public async Task<IActionResult> OnPostGenerateCoachAsync(long id, string? sourceId,
        [FromForm] Guid? connectionVersion, [FromForm] Guid? reviewVersion, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var started = Stopwatch.GetTimestamp();
        if (string.IsNullOrWhiteSpace(sourceId) ||
            await sessions.FindSummaryAsync(userId, sourceId, id, cancellationToken) is not { } session)
        {
            return NotFound();
        }

        if (!ModelState.IsValid || connectionVersion is null)
        {
            return BadRequest();
        }

        var result = await coachGeneration.GenerateAsync(userId, session.SourceId, id, connectionVersion,
            reviewVersion, cancellationToken);
        var local = Stopwatch.GetElapsedTime(started) - result.ProviderDuration;
        Response.Headers["Server-Timing"] =
            FormattableString.Invariant($"companion;dur={local.TotalMilliseconds:F1}, provider;dur={result.ProviderDuration.TotalMilliseconds:F1}");
        if (Request.Headers["X-Coach-Feedback"] == "1")
        {
            if (result.Review is not { } review)
            {
                return new JsonResult(new { message = result.Error }) { StatusCode = StatusCodes.Status409Conflict };
            }

            Response.Headers["X-Coach-Review-Version"] = review.Version.ToString();
            return Partial("_SessionCoachFeedback", FeedbackPanel(session, review));
        }

        CoachAnalysisError = result.Error;
        if (result.Review is not null)
        {
            CoachAnalysisStatus = "AI Coach analysis saved.";
        }

        return RedirectToPage("/Sessions/Details", null, new { id, sourceId = session.SourceId }, "coach-feedback");
    }

    public Task<IActionResult> OnPostSaveCoachNotesAsync(long id, string? sourceId, [FromForm] string? noteText,
        [FromForm] Guid? noteVersion, CancellationToken cancellationToken) =>
        SaveCoachTextAsync(id, sourceId, noteText, noteVersion, isFeedback: false, cancellationToken);

    public Task<IActionResult> OnPostSaveCoachFeedbackAsync(long id, string? sourceId, [FromForm] string? feedbackText,
        [FromForm] Guid? feedbackVersion, CancellationToken cancellationToken) =>
        SaveCoachTextAsync(id, sourceId, feedbackText, feedbackVersion, isFeedback: true, cancellationToken);

    private async Task<IActionResult> SaveCoachTextAsync(long id, string? sourceId, string? draft,
        Guid? version, bool isFeedback, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(sourceId) || !await coachPreferences.IsEnabledAsync(userId, cancellationToken) ||
            await sessions.FindSummaryAsync(userId, sourceId, id, cancellationToken) is not { } session)
        {
            return NotFound();
        }

        var normalized = CoachPrompt.NormalizeText(draft);
        var error = isFeedback ? SessionCoachText.FeedbackError(normalized) : SessionCoachText.NoteError(normalized);
        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
        }

        if (ModelState.IsValid)
        {
            var saved = isFeedback
                ? version.HasValue && await coachText.SaveReviewAsync(userId, session.SourceId, id, normalized!, version,
                    cancellationToken) is not null
                : await coachText.SaveNoteAsync(userId, session.SourceId, id, normalized!, version, cancellationToken);
            if (saved)
            {
                return RedirectToPage("/Sessions/Details", null, new { id, sourceId = session.SourceId },
                    isFeedback ? "coach-feedback" : "coach-personal-notes");
            }

            ModelState.AddModelError(string.Empty, isFeedback
                ? "The saved feedback changed. Copy your draft before reloading the session."
                : "The saved notes changed. Copy your draft before reloading the session.");
            Response.StatusCode = StatusCodes.Status409Conflict;
        }

        await LoadAsync(userId, session.SourceId, id, cancellationToken);
        if (Overview is null)
        {
            return NotFound();
        }

        await LoadDisplayPreferencesAsync(userId, Overview.Summary, cancellationToken);
        EditingCoachText = isFeedback ? "feedback" : "notes";
        EditDraft = new(normalized, version);
        return Page();
    }

    private async Task<IActionResult> ReadPreviewAsync(long id, string? sourceId, bool includeStats, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await LoadAsync(userId, sourceId, id, cancellationToken);
        if (Overview is not { } overview)
        {
            return NotFound();
        }

        var colors = await appearance.ReadColorsAsync(userId, overview.Summary.SourceId, cancellationToken);
        var balls = overview.Balls.Select(ball => new
        {
            ball.Name,
            PhotoUrl = GetBallPhotoUrl(ball.Key),
            Color = ball.Key is { } key ? colors.GetValueOrDefault(key) : null
        });
        if (!includeStats)
        {
            return new JsonResult(balls);
        }

        var units = await measurements.ReadAsync(userId, cancellationToken);
        var stats = SessionCardStats.Format(overview, SessionCardStats.DefaultMetrics, units);
        return new JsonResult(new { Balls = balls, Stats = stats });
    }

    public async Task<IActionResult> OnPostSaveColumnsAsync(long id, string? sourceId, [FromForm] string[]? columns, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await preferences.SaveAsync(userId, columns ?? [], cancellationToken);
        return RedirectToPage("/Sessions/Details", null, new { id, sourceId }, "throws");
    }

    public async Task<IActionResult> OnPostResetColumnsAsync(long id, string? sourceId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await preferences.ResetAsync(userId, cancellationToken);
        return RedirectToPage("/Sessions/Details", null, new { id, sourceId }, "throws");
    }

    public async Task<IActionResult> OnPostBaselineAsync(long id, string? sourceId, [FromForm] bool? included, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (included is null)
        {
            return BadRequest();
        }

        var session = await sessions.FindSummaryAsync(userId, sourceId, id, cancellationToken);
        if (session is null)
        {
            return NotFound();
        }

        await baselinePreferences.SetIncludedAsync(userId, session.SourceId, id, included.Value, cancellationToken);
        return RedirectToPage("/Sessions/Details", new { id, sourceId });
    }

    private async Task LoadDisplayPreferencesAsync(string userId, SessionSummary session, CancellationToken cancellationToken)
    {
        Columns = await preferences.ReadAsync(userId, cancellationToken);
        IncludeInBaseline = !await baselinePreferences.IsExcludedAsync(userId, session.SourceId, session.Id, cancellationToken);
        Units = await measurements.ReadAsync(userId, cancellationToken);
        if (await coachPreferences.IsEnabledAsync(userId, cancellationToken))
        {
            CoachContent = await coachText.ReadAsync(userId, session.SourceId, session.Id, cancellationToken);
            if (await coachConnections.ReadAsync(userId, cancellationToken) is { Connected: true } connection)
            {
                ConnectedCoach = true;
                CoachConnectionVersion = connection.Version;
                CoachProviderLabel = (await coachEndpoints.ResolveAsync(connection, cancellationToken))?.Label;
            }
        }
    }

    private async Task LoadAsync(string userId, string? sourceId, long id, CancellationToken cancellationToken)
    {
        Overview = await sessions.FindAsync(userId, sourceId, id, cancellationToken);
        if (Overview is not null)
        {
            PhotoKeys = await appearance.FindPhotosAsync(userId, Overview.Summary.SourceId,
                Overview.Balls.Select(ball => ball.Key).OfType<BallKey>(), cancellationToken);
        }
    }
}
