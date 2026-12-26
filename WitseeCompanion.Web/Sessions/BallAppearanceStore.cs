using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Sessions;

public sealed class BallAppearanceStore(CompanionDbContext database)
{
    public async Task<HashSet<BallKey>> FindPhotosAsync(
        string userId, string sourceId, IEnumerable<BallKey> balls, CancellationToken cancellationToken)
    {
        var ids = balls.Select(ball => ball.Id).Distinct().ToArray();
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

    public Task<Dictionary<BallKey, string>> ReadColorsAsync(string userId, string sourceId, CancellationToken cancellationToken) =>
        database.BallColorPreferences.Where(item => item.UserId == userId && item.SourceId == sourceId)
            .Select(item => new { item.IsUserBall, item.BallId, item.Color })
            .ToDictionaryAsync(item => new BallKey(item.IsUserBall, item.BallId), item => item.Color, cancellationToken);

    public async Task<byte[]?> ReadPhotoAsync(string userId, string? sourceId, BallKey key, CancellationToken cancellationToken)
    {
        var matches = await database.BallPhotos.Where(photo => photo.UserId == userId &&
            (sourceId == null || photo.SourceId == sourceId) && photo.IsUserBall == key.IsUserBall && photo.BallId == key.Id)
            .Select(photo => photo.Image).Take(2).ToListAsync(cancellationToken);
        return matches.Count == 1 ? matches[0] : null;
    }

    public Task<int> SavePhotoAsync(string userId, string sourceId, BallKey key, byte[] image, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BallPhotos" ("UserId", "SourceId", "IsUserBall", "BallId", "Image")
            SELECT {userId}, {sourceId}, {key.IsUserBall}, {key.Id}, {image}
            WHERE EXISTS (SELECT 1 FROM "ArchiveSources" WHERE "UserId" = {userId} AND "Id" = {sourceId})
            ON CONFLICT ("UserId", "SourceId", "IsUserBall", "BallId") DO UPDATE SET "Image" = excluded."Image";
            """, cancellationToken);

    public Task RemovePhotoAsync(string userId, string sourceId, BallKey key, CancellationToken cancellationToken) =>
        database.BallPhotos.Where(item => item.UserId == userId && item.SourceId == sourceId &&
            item.IsUserBall == key.IsUserBall && item.BallId == key.Id).ExecuteDeleteAsync(cancellationToken);

    public Task<int> SaveColorAsync(string userId, string sourceId, BallKey key, string color, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BallColorPreferences" ("UserId", "SourceId", "IsUserBall", "BallId", "Color")
            SELECT {userId}, {sourceId}, {key.IsUserBall}, {key.Id}, {color}
            WHERE EXISTS (SELECT 1 FROM "ArchiveSources" WHERE "UserId" = {userId} AND "Id" = {sourceId})
            ON CONFLICT ("UserId", "SourceId", "IsUserBall", "BallId") DO UPDATE SET "Color" = excluded."Color";
            """, cancellationToken);

    public Task ResetColorAsync(string userId, string sourceId, BallKey key, CancellationToken cancellationToken) =>
        database.BallColorPreferences.Where(item => item.UserId == userId && item.SourceId == sourceId &&
            item.IsUserBall == key.IsUserBall && item.BallId == key.Id).ExecuteDeleteAsync(cancellationToken);
}
