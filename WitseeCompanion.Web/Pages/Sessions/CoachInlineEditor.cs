using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Pages.Sessions;

public sealed record CoachTextDraft(string? Text, Guid? Version);

public sealed record CoachInlineEditor(long SessionId, string SourceId, bool IsFeedback, string? Text, Guid? Version,
    bool Editing, CoachTextDraft? Draft)
{
    public string Kind => IsFeedback ? "feedback" : "notes";
    public string Section => IsFeedback ? "coach-feedback" : "coach-personal-notes";
}

public sealed record CoachFeedbackPanel(CoachReview? Review, CoachInlineEditor Editor);
