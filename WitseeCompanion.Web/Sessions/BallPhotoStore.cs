using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Sessions;

public sealed class BallPhotoStore(CompanionDbContext database)
{
    public async Task<HashSet<BallKey>> FindKeysAsync(
        string userId, IEnumerable<SessionBall> balls, CancellationToken cancellationToken)
    {
        var ids = balls.Where(ball => ball.Key.HasValue).Select(ball => ball.Key!.Value.Id).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        var keys = await database.BallPhotos
            .Where(photo => photo.UserId == userId && ids.Contains(photo.BallId))
            .Select(photo => new BallKey(photo.IsUserBall, photo.BallId))
            .ToListAsync(cancellationToken);

        return keys.ToHashSet();
    }

    public Task<byte[]?> ReadAsync(string userId, BallKey key, CancellationToken cancellationToken)
    {
        return database.BallPhotos
            .Where(photo => photo.UserId == userId && photo.IsUserBall == key.IsUserBall && photo.BallId == key.Id)
            .Select(photo => photo.Image)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task SaveAsync(string userId, BallKey key, byte[] image, CancellationToken cancellationToken)
    {
        return database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BallPhotos" ("UserId", "IsUserBall", "BallId", "Image")
            VALUES ({userId}, {key.IsUserBall}, {key.Id}, {image})
            ON CONFLICT ("UserId", "IsUserBall", "BallId") DO UPDATE SET "Image" = excluded."Image";
            """, cancellationToken);
    }
}
