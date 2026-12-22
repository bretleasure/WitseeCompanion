using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Sessions;

public sealed class BaselinePreferences(CompanionDbContext database)
{
    public Task<bool> IsExcludedAsync(string userId, long sessionId, CancellationToken cancellationToken) =>
        database.BaselineExclusions.AnyAsync(item => item.UserId == userId && item.SessionId == sessionId, cancellationToken);

    public async Task<HashSet<long>> ReadExcludedAsync(string userId, CancellationToken cancellationToken)
    {
        var ids = await database.BaselineExclusions.Where(item => item.UserId == userId)
            .Select(item => item.SessionId).ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    public Task SetIncludedAsync(string userId, long sessionId, bool included, CancellationToken cancellationToken)
    {
        if (included)
        {
            return database.BaselineExclusions.Where(item => item.UserId == userId && item.SessionId == sessionId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        return database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BaselineExclusions" ("UserId", "SessionId")
            VALUES ({userId}, {sessionId})
            ON CONFLICT ("UserId", "SessionId") DO NOTHING;
            """, cancellationToken);
    }
}
