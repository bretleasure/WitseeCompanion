using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Coach;

public sealed record SessionCoachContent(SessionNote? Note, CoachReview? Review);

public sealed class SessionCoachText(CompanionDbContext database)
{
    public const int NoteLimit = 4000;
    public const int FeedbackLimit = 20000;

    public async Task<SessionCoachContent> ReadAsync(
        string userId, string sourceId, long id, CancellationToken cancellationToken)
    {
        var note = await Notes(userId, sourceId).AsNoTracking()
            .SingleOrDefaultAsync(item => item.SessionId == id, cancellationToken);
        var review = await Reviews(userId, sourceId).AsNoTracking()
            .SingleOrDefaultAsync(item => item.SessionId == id, cancellationToken);
        return new(note, review);
    }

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

    internal async Task<bool> SaveReviewAsync(string userId, string sourceId, long id,
        string markdown, Guid? version, CancellationToken cancellationToken)
    {
        if (!await ParentExistsAsync(userId, sourceId, id, cancellationToken))
        {
            return false;
        }

        var review = await Reviews(userId, sourceId).SingleOrDefaultAsync(item => item.SessionId == id, cancellationToken);
        if (review?.Version != version)
        {
            return false;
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
        review.ModifiedAtUtc = now;
        review.Version = Guid.NewGuid();
        return await SaveAsync(cancellationToken);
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
