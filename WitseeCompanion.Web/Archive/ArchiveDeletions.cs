using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Archive;

public sealed class ArchiveDeletions(CompanionDbContext database)
{
    internal Task<bool> IsSessionDeletedAsync(string userId, string sourceId, long sessionId, CancellationToken cancellationToken) =>
        ForSession(userId, sourceId, sessionId).AnyAsync(item => item.ThrowId == 0, cancellationToken);

    internal async Task<HashSet<long>> ReadDeletedThrowsAsync(
        string userId, string sourceId, long sessionId, CancellationToken cancellationToken)
    {
        var throws = await ForSession(userId, sourceId, sessionId).Where(item => item.ThrowId > 0)
            .Select(item => item.ThrowId).ToListAsync(cancellationToken);
        return throws.ToHashSet();
    }

    public async Task<bool> DeleteAsync(
        string userId, string sourceId, long sessionId, long? throwId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sourceId) || sessionId <= 0 || throwId is <= 0)
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var records = ForSession(userId, sourceId, sessionId);
        var targetId = throwId ?? 0;
        if (await records.AnyAsync(item => item.ThrowId == 0 || item.ThrowId == targetId, cancellationToken))
        {
            return true;
        }

        int deleted;
        if (throwId is { } id)
        {
            deleted = await database.ArchivedThrows.Where(item => item.UserId == userId && item.SourceId == sourceId &&
                item.SessionId == sessionId && item.ThrowId == id).ExecuteDeleteAsync(cancellationToken);
        }
        else
        {
            // The session foreign key cascades to all archived throw payloads.
            deleted = await database.ArchivedSessions.Where(item => item.UserId == userId && item.SourceId == sourceId &&
                item.SessionId == sessionId).ExecuteDeleteAsync(cancellationToken);
        }

        if (deleted == 0)
        {
            return false;
        }

        if (throwId is null)
        {
            await records.ExecuteDeleteAsync(cancellationToken);
            await database.BaselineExclusions.Where(item => item.UserId == userId && item.SourceId == sourceId &&
                item.SessionId == sessionId).ExecuteDeleteAsync(cancellationToken);
        }

        database.ArchivedDeletions.Add(new ArchivedDeletion
        {
            UserId = userId,
            SourceId = sourceId,
            SessionId = sessionId,
            ThrowId = targetId
        });
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private IQueryable<ArchivedDeletion> ForSession(string userId, string sourceId, long sessionId) =>
        database.ArchivedDeletions.Where(item => item.UserId == userId && item.SourceId == sourceId && item.SessionId == sessionId);
}
