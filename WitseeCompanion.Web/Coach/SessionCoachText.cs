using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Coach;

public sealed record SessionCoachContent(SessionNote? Note, CoachReview? Review);

internal sealed record ConnectedCoachReview(string Provider, string Model, string InputRevision);

public sealed class SessionCoachText(CompanionDbContext database)
{
    public const int NoteLimit = 4000;
    public const int FeedbackLimit = 20000;

    internal static string? NoteError(string? text) => string.IsNullOrWhiteSpace(text)
        ? "Enter personal notes."
        : text.Length > NoteLimit ? $"Use {NoteLimit:N0} characters or fewer." : null;

    internal static string? FeedbackError(string? text) => string.IsNullOrWhiteSpace(text)
        ? "Enter feedback to continue."
        : text.Length > FeedbackLimit ? $"Use {FeedbackLimit:N0} characters or fewer." : null;

    public async Task<SessionCoachContent> ReadAsync(
        string userId, string sourceId, long id, CancellationToken cancellationToken)
    {
        var note = await Notes(userId, sourceId).AsNoTracking()
            .SingleOrDefaultAsync(item => item.SessionId == id, cancellationToken);
        var review = await ReadReviewAsync(userId, sourceId, id, cancellationToken);
        return new(note, review);
    }

    internal Task<CoachReview?> ReadReviewAsync(string userId, string sourceId, long id, CancellationToken cancellationToken) =>
        Reviews(userId, sourceId).AsNoTracking().SingleOrDefaultAsync(item => item.SessionId == id, cancellationToken);

    internal Task<Dictionary<long, string>> ReadNotesAsync(
        string userId, string sourceId, long[] ids, CancellationToken cancellationToken) =>
        Notes(userId, sourceId).Where(item => ids.Contains(item.SessionId))
            .ToDictionaryAsync(item => item.SessionId, item => item.Text, cancellationToken);

    internal async Task<HashSet<long>> ReadReviewedIdsAsync(
        string userId, string sourceId, CancellationToken cancellationToken)
    {
        var ids = await Reviews(userId, sourceId).Select(item => item.SessionId).ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    internal Task<Dictionary<long, string>> ReadFeedbackAsync(
        string userId, string sourceId, long[] ids, CancellationToken cancellationToken) =>
        Reviews(userId, sourceId).Where(item => ids.Contains(item.SessionId))
            .ToDictionaryAsync(item => item.SessionId, item => item.Markdown, cancellationToken);

    internal async Task<bool> SaveNoteAsync(string userId, string sourceId, long id,
        string text, Guid? version, CancellationToken cancellationToken)
    {
        if (!await ParentExistsAsync(userId, sourceId, id, cancellationToken))
        {
            return false;
        }

        var note = await Notes(userId, sourceId).SingleOrDefaultAsync(item => item.SessionId == id, cancellationToken);
        if (note?.Version != version)
        {
            return false;
        }

        if (note is null)
        {
            note = new SessionNote { UserId = userId, SourceId = sourceId, SessionId = id, Text = text };
            database.SessionNotes.Add(note);
        }

        note.Text = text;
        note.ModifiedAtUtc = DateTime.UtcNow;
        note.Version = Guid.NewGuid();
        return await SaveAsync(cancellationToken);
    }

    internal async Task<CoachReview?> SaveReviewAsync(string userId, string sourceId, long id,
        string markdown, Guid? version, CancellationToken cancellationToken, bool pasted = false,
        ConnectedCoachReview? connected = null)
    {
        if (!await ParentExistsAsync(userId, sourceId, id, cancellationToken))
        {
            return null;
        }

        var review = await Reviews(userId, sourceId).SingleOrDefaultAsync(item => item.SessionId == id, cancellationToken);
        if (review?.Version != version)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        if (review is null)
        {
            review = new CoachReview
            {
                UserId = userId, SourceId = sourceId, SessionId = id, Markdown = markdown, CreatedAtUtc = now
            };
            database.CoachReviews.Add(review);
        }

        review.Markdown = markdown;
        if (connected is not null || pasted)
        {
            review.Origin = connected is null ? "Pasted" : "Connected";
            review.Provider = connected?.Provider;
            review.Model = connected?.Model;
            review.PromptVersion = connected is null ? null : CoachPrompt.Version;
            review.SchemaVersion = connected is null ? null : CoachPreparation.SchemaVersion;
            review.InputRevision = connected?.InputRevision;
        }

        review.ModifiedAtUtc = now;
        review.Version = Guid.NewGuid();
        return await SaveAsync(cancellationToken) ? review : null;
    }

    internal async Task<CoachReview?> SaveConnectedReviewAsync(string userId, string sourceId, long id, string markdown,
        Guid? reviewVersion, Guid connectionVersion, ConnectedCoachReview connected, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (!await database.CoachPreferences.AnyAsync(item => item.UserId == userId && item.Enabled, cancellationToken) ||
            !await database.CoachConnections.AnyAsync(item => item.UserId == userId && item.Connected &&
                item.Version == connectionVersion, cancellationToken) ||
            await SaveReviewAsync(userId, sourceId, id, markdown, reviewVersion, cancellationToken, connected: connected) is not { } review)
        {
            return null;
        }

        await transaction.CommitAsync(cancellationToken);
        return review;
    }

    internal Task<int> DeleteNoteAsync(string userId, string sourceId, long id, Guid? version,
        CancellationToken cancellationToken) =>
        Notes(userId, sourceId).Where(item => item.SessionId == id && item.Version == version)
            .ExecuteDeleteAsync(cancellationToken);

    internal Task<int> DeleteReviewAsync(string userId, string sourceId, long id, Guid? version,
        CancellationToken cancellationToken) =>
        Reviews(userId, sourceId).Where(item => item.SessionId == id && item.Version == version)
            .ExecuteDeleteAsync(cancellationToken);

    private IQueryable<SessionNote> Notes(string userId, string sourceId) =>
        database.SessionNotes.Where(item => item.UserId == userId && item.SourceId == sourceId);

    private IQueryable<CoachReview> Reviews(string userId, string sourceId) =>
        database.CoachReviews.Where(item => item.UserId == userId && item.SourceId == sourceId);

    private Task<bool> ParentExistsAsync(string userId, string sourceId, long id, CancellationToken cancellationToken) =>
        database.ArchivedSessions.AnyAsync(item => item.UserId == userId && item.SourceId == sourceId &&
            item.SessionId == id, cancellationToken);

    private async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException ||
            exception.InnerException is SqliteException { SqliteExtendedErrorCode: 787 or 1555 or 2067 })
        {
            // The session or text changed after the editor loaded.
            return false;
        }
    }
}
