using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Sessions;

public sealed class ThrowColumnPreferences(CompanionDbContext database)
{
    public async Task<IReadOnlyList<ThrowColumn>> ReadAsync(string userId, CancellationToken cancellationToken)
    {
        var keys = await database.ThrowColumnPreferences.Where(preference => preference.UserId == userId)
            .Select(preference => preference.ColumnKeys)
            .SingleOrDefaultAsync(cancellationToken);

        if (keys is null)
        {
            return ThrowColumns.Defaults;
        }

        var columns = ThrowColumns.Select(keys.Split(',', StringSplitOptions.RemoveEmptyEntries));
        return keys.Length > 0 && columns.Count == 0 ? ThrowColumns.Defaults : columns;
    }

    public Task SaveAsync(string userId, IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        var selection = string.Join(',', ThrowColumns.Select(keys).Select(column => column.Key));
        return database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "ThrowColumnPreferences" ("UserId", "ColumnKeys")
            VALUES ({userId}, {selection})
            ON CONFLICT ("UserId") DO UPDATE SET "ColumnKeys" = excluded."ColumnKeys";
            """, cancellationToken);
    }

    public Task ResetAsync(string userId, CancellationToken cancellationToken) =>
        database.ThrowColumnPreferences.Where(preference => preference.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
}
