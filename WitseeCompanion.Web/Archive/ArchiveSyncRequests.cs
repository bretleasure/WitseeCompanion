using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Archive;

public sealed class ArchiveSyncRequests(CompanionDbContext database, ArchiveSyncWorker worker)
{
    public Task<ArchiveSyncStatus?> ReadStatusAsync(string userId, CancellationToken cancellationToken)
    {
        var running = worker.IsRunning(userId);
        return database.WitseeCredentials.Where(item => item.UserId == userId)
            .Select(item => new ArchiveSyncStatus(running, item.SyncRequestedAtUtc != null, item.LastSyncResult))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public bool AutomaticSyncEnabled => worker.Interval > TimeSpan.Zero;

    public void NotifyCredentialSaved()
    {
        if (AutomaticSyncEnabled)
        {
            worker.Wake();
        }
    }

    public async Task<bool> QueueAsync(string userId, bool recheck, CancellationToken cancellationToken)
    {
        var requestedAt = DateTime.UtcNow;
        var updated = await database.WitseeCredentials.Where(item => item.UserId == userId)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.SyncRequestedAtUtc, requestedAt)
                .SetProperty(item => item.RecheckRequested, item => recheck || item.RecheckRequested), cancellationToken);
        if (updated > 0)
        {
            worker.Wake();
        }

        return updated > 0;
    }
}

public sealed record ArchiveSyncStatus(bool Running, bool Queued, ArchiveImportResult? LastResult);
