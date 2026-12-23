using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Sessions;

public sealed record BaselineSessionKey(string SourceId, long SessionId);

public sealed class BaselinePreferences(CompanionDbContext database)
{
    public Task<bool> IsExcludedAsync(string userId, string sourceId, long sessionId, CancellationToken cancellationToken) =>
        database.BaselineExclusions.AnyAsync(item => item.UserId == userId && item.SourceId == sourceId && item.SessionId == sessionId, cancellationToken);

    public async Task<HashSet<BaselineSessionKey>> ReadExcludedAsync(string userId, CancellationToken cancellationToken)
    {
        var ids = await database.BaselineExclusions.Where(item => item.UserId == userId)
            .Select(item => new BaselineSessionKey(item.SourceId, item.SessionId)).ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    public Task SetIncludedAsync(string userId, string sourceId, long sessionId, bool included, CancellationToken cancellationToken)
    {
        if (included)
        {
            return database.BaselineExclusions.Where(item => item.UserId == userId && item.SourceId == sourceId && item.SessionId == sessionId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        return database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BaselineExclusions" ("UserId", "SourceId", "SessionId")
            VALUES ({userId}, {sourceId}, {sessionId})
            ON CONFLICT ("UserId", "SourceId", "SessionId") DO NOTHING;
            """, cancellationToken);
    }
}
