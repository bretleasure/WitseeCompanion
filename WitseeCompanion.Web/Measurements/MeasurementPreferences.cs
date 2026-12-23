using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Measurements;

public sealed class MeasurementPreferences(CompanionDbContext database)
{
    public Task<UnitSystem> ReadAsync(string userId, CancellationToken cancellationToken) =>
        database.MeasurementPreferences.Where(preference => preference.UserId == userId)
            .Select(preference => preference.UnitSystem)
            .SingleOrDefaultAsync(cancellationToken);

    public Task SaveAsync(string userId, UnitSystem units, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "MeasurementPreferences" ("UserId", "UnitSystem")
            VALUES ({userId}, {(int)units})
            ON CONFLICT ("UserId") DO UPDATE SET "UnitSystem" = excluded."UnitSystem";
            """, cancellationToken);
}
