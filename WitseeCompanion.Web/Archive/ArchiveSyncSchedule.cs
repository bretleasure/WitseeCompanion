using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Archive;

public sealed class ArchiveSyncSchedule(CompanionDbContext database, IConfiguration configuration)
{
    private const int DefaultIntervalMinutes = 60;

    internal async Task<int> ReadIntervalMinutesAsync(CancellationToken cancellationToken)
    {
        var savedInterval = await database.ArchiveSyncSettings
            .Where(settings => settings.Id == ArchiveSyncSettings.SingletonId)
            .Select(settings => (int?)settings.IntervalMinutes)
            .SingleOrDefaultAsync(cancellationToken);

        return savedInterval ?? Math.Max(0, configuration.GetValue<int?>("Archive:SyncIntervalMinutes") ?? DefaultIntervalMinutes);
    }

    internal async Task SaveIntervalMinutesAsync(int minutes, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minutes);

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var settings = await database.ArchiveSyncSettings.FindAsync([ArchiveSyncSettings.SingletonId], cancellationToken);
        if (settings is null)
        {
            settings = new ArchiveSyncSettings();
            database.ArchiveSyncSettings.Add(settings);
        }

        settings.IntervalMinutes = minutes;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
