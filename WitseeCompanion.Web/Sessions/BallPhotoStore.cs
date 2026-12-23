using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Sessions;

public sealed class BallPhotoStore(CompanionDbContext database)
{
    public async Task<HashSet<BallKey>> FindKeysAsync(
        string userId, string sourceId, IEnumerable<SessionBall> balls, CancellationToken cancellationToken)
    {
        var ids = balls.Where(ball => ball.Key.HasValue).Select(ball => ball.Key!.Value.Id).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        var keys = await database.BallPhotos
            .Where(photo => photo.UserId == userId && photo.SourceId == sourceId && ids.Contains(photo.BallId))
            .Select(photo => new BallKey(photo.IsUserBall, photo.BallId))
            .ToListAsync(cancellationToken);

        return keys.ToHashSet();
    }

    public async Task<byte[]?> ReadAsync(string userId, string? sourceId, BallKey key, CancellationToken cancellationToken)
    {
        var matches = await database.BallPhotos.Where(photo => photo.UserId == userId &&
            (sourceId == null || photo.SourceId == sourceId) && photo.IsUserBall == key.IsUserBall && photo.BallId == key.Id)
            .Select(photo => photo.Image).Take(2).ToListAsync(cancellationToken);
        return matches.Count == 1 ? matches[0] : null;
    }

    public Task SaveAsync(string userId, string sourceId, BallKey key, byte[] image, CancellationToken cancellationToken)
    {
        return database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BallPhotos" ("UserId", "SourceId", "IsUserBall", "BallId", "Image")
            VALUES ({userId}, {sourceId}, {key.IsUserBall}, {key.Id}, {image})
            ON CONFLICT ("UserId", "SourceId", "IsUserBall", "BallId") DO UPDATE SET "Image" = excluded."Image";
            """, cancellationToken);
    }
}
