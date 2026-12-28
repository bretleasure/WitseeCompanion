using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Coach;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Sessions;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class CoachTextModel(SessionBrowser sessions, SessionCoachText store, CoachPreferences preferences,
    UserManager<IdentityUser> users) : PageModel
{
    [BindProperty, FromForm]
    public string? Text { get; set; }

    [BindProperty, FromForm]
    public Guid? Version { get; set; }

    [BindProperty, FromForm]
    public bool Confirm { get; set; }

    public SessionSummary Session { get; private set; } = null!;
    public bool IsFeedback { get; private set; }
    public bool IsPasting { get; private set; }
    public bool IsDeleting { get; private set; }
    public bool ShowPreview { get; private set; }
    public string Title { get; private set; } = "";

    public IActionResult OnGet() => NotFound();

    public IActionResult OnPost() => NotFound();

    public Task<IActionResult> OnGetNotesAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        EditAsync(id, sourceId, TextAction.EditNotes, cancellationToken);

    public Task<IActionResult> OnGetFeedbackAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        EditAsync(id, sourceId, TextAction.EditFeedback, cancellationToken);

    public Task<IActionResult> OnGetPasteFeedbackAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        EditAsync(id, sourceId, TextAction.PasteFeedback, cancellationToken);

    public Task<IActionResult> OnGetConfirmDeleteNotesAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        EditAsync(id, sourceId, TextAction.DeleteNotes, cancellationToken);

    public Task<IActionResult> OnGetConfirmDeleteFeedbackAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        EditAsync(id, sourceId, TextAction.DeleteFeedback, cancellationToken);

    public Task<IActionResult> OnPostSaveNotesAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        WriteAsync(id, sourceId, TextAction.EditNotes, preview: false, cancellationToken);

    public Task<IActionResult> OnPostPreviewFeedbackAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        WriteAsync(id, sourceId, TextAction.EditFeedback, preview: true, cancellationToken);

    public Task<IActionResult> OnPostSaveFeedbackAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        WriteAsync(id, sourceId, TextAction.EditFeedback, preview: false, cancellationToken);

    public Task<IActionResult> OnPostPreviewPastedFeedbackAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        WriteAsync(id, sourceId, TextAction.PasteFeedback, preview: true, cancellationToken);

    public Task<IActionResult> OnPostSavePastedFeedbackAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        WriteAsync(id, sourceId, TextAction.PasteFeedback, preview: false, cancellationToken);

    public Task<IActionResult> OnPostDeleteNotesAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        WriteAsync(id, sourceId, TextAction.DeleteNotes, preview: false, cancellationToken);

    public Task<IActionResult> OnPostDeleteFeedbackAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        WriteAsync(id, sourceId, TextAction.DeleteFeedback, preview: false, cancellationToken);

    private async Task<IActionResult> EditAsync(long id, string? sourceId, TextAction action, CancellationToken cancellationToken)
    {
        if (await LoadSessionAsync(id, sourceId, action, cancellationToken) is not { } userId)
        {
            return SessionUnavailable();
        }

        var content = await store.ReadAsync(userId, Session.SourceId, id, cancellationToken);
        Version = IsFeedback ? content.Review?.Version : content.Note?.Version;
        if (Version is null && (IsDeleting || action == TextAction.EditFeedback))
        {
            return NotFound();
        }

        if (!IsDeleting && !IsPasting)
        {
            return RedirectToPage("/Sessions/Details", null, new
            {
                id, sourceId = Session.SourceId, edit = IsFeedback ? "feedback" : "notes"
            }, IsFeedback ? "coach-feedback" : "coach-personal-notes");
        }

        return Page();
    }

    private async Task<IActionResult> WriteAsync(
        long id, string? sourceId, TextAction action, bool preview, CancellationToken cancellationToken)
    {
        if (await LoadSessionAsync(id, sourceId, action, cancellationToken) is not { } userId)
        {
            return SessionUnavailable();
        }

        if (!preview && (IsDeleting || (IsFeedback && Version.HasValue)) && !Confirm)
        {
            ModelState.AddModelError(nameof(Confirm), IsDeleting
                ? "Confirm that you want to delete this text."
                : "Confirm that you want to replace the saved feedback.");
        }

        var normalized = CoachPrompt.NormalizeText(Text);
        var error = IsFeedback ? SessionCoachText.FeedbackError(normalized) : SessionCoachText.NoteError(normalized);
        if (!IsDeleting && error is not null)
        {
            ModelState.AddModelError(nameof(Text), error);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (preview)
        {
            Text = normalized;
            ShowPreview = true;
            return Page();
        }

        var saved = action switch
        {
            TextAction.DeleteFeedback => await store.DeleteReviewAsync(userId, Session.SourceId, id, Version, cancellationToken) == 1,
            TextAction.DeleteNotes => await store.DeleteNoteAsync(userId, Session.SourceId, id, Version, cancellationToken) == 1,
            TextAction.EditFeedback or TextAction.PasteFeedback =>
                await store.SaveReviewAsync(userId, Session.SourceId, id, normalized!, Version, cancellationToken, pasted: IsPasting) is not null,
            _ => await store.SaveNoteAsync(userId, Session.SourceId, id, normalized!, Version, cancellationToken)
        };

        if (!saved)
        {
            ModelState.AddModelError(string.Empty, "The saved text or session changed. Copy any unsaved text before returning to the session.");
            Response.StatusCode = StatusCodes.Status409Conflict;
            return Page();
        }

        return RedirectToPage("/Sessions/Details", null, new { id, sourceId = Session.SourceId }, "coach");
    }

    private async Task<string?> LoadSessionAsync(long id, string? sourceId, TextAction action, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null || string.IsNullOrWhiteSpace(sourceId) || !await preferences.IsEnabledAsync(userId, cancellationToken) ||
            await sessions.FindSummaryAsync(userId, sourceId, id, cancellationToken) is not { } session)
        {
            return null;
        }

        Session = session;
        IsFeedback = action is TextAction.EditFeedback or TextAction.PasteFeedback or TextAction.DeleteFeedback;
        IsPasting = action == TextAction.PasteFeedback;
        IsDeleting = action is TextAction.DeleteNotes or TextAction.DeleteFeedback;
        Title = action switch
        {
            TextAction.EditNotes => "Personal notes",
            TextAction.EditFeedback => Version.HasValue || HttpMethods.IsGet(Request.Method) ? "Edit feedback" : "Paste feedback",
            TextAction.PasteFeedback => "Paste feedback",
            TextAction.DeleteNotes => "Delete personal notes",
            _ => "Delete AI Coach feedback"
        };
        return userId;
    }

    private IActionResult SessionUnavailable() => users.GetUserId(User) is null ? Unauthorized() : NotFound();

    private enum TextAction { EditNotes, EditFeedback, PasteFeedback, DeleteNotes, DeleteFeedback }
}
