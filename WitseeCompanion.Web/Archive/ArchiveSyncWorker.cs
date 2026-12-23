using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Archive;

public sealed class ArchiveSyncWorker(
    IServiceScopeFactory scopes, ILogger<ArchiveSyncWorker> logger) : BackgroundService
{
    private readonly Channel<byte> _wakeups = Channel.CreateBounded<byte>(1);
    private volatile string? _activeUserId;

    internal bool IsRunning(string userId) => _activeUserId == userId;

    internal void Wake() => _wakeups.Writer.TryWrite(0);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var work = await FindWorkAsync(stoppingToken);
                if (work is not null)
                {
                    await RunAsync(work, stoppingToken);
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning("Could not process the Witsee sync queue ({ErrorType}).", exception.GetType().Name);
            }

            using var idle = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            idle.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                await _wakeups.Reader.ReadAsync(idle.Token);
            }
            catch (OperationCanceledException) when (idle.IsCancellationRequested)
            {
                // Check the durable queue again after a timeout or stop.
            }
        }
    }

    private async Task<SyncWork?> FindWorkAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var schedule = scope.ServiceProvider.GetRequiredService<ArchiveSyncSchedule>();
        var minutes = await schedule.ReadIntervalMinutesAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var cutoff = now.AddTicks(-Math.Min(now.Ticks, TimeSpan.FromMinutes(minutes).Ticks));
        var periodic = minutes > 0;
        return await database.WitseeCredentials
            .Where(item => item.SyncRequestedAtUtc != null ||
                periodic && (item.LastSyncAttemptAtUtc == null || item.LastSyncAttemptAtUtc <= cutoff))
            .OrderByDescending(item => item.SyncRequestedAtUtc.HasValue)
            .ThenBy(item => item.SyncRequestedAtUtc)
            .ThenBy(item => item.LastSyncAttemptAtUtc)
            .ThenBy(item => item.UserId)
            .Select(item => new SyncWork(item.UserId, item.ProtectedToken, item.SyncRequestedAtUtc, item.RecheckRequested))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task RunAsync(SyncWork work, CancellationToken cancellationToken)
    {
        _activeUserId = work.UserId;
        try
        {
            ArchiveImportResult result;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var importer = scope.ServiceProvider.GetRequiredService<ArchiveImporter>();
                result = await importer.ImportAsync(work.UserId, work.CredentialVersion, work.Recheck, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning("Witsee archive sync failed ({ErrorType}).", exception.GetType().Name);
                result = ArchiveImportResult.StorageUnavailable;
            }

            await RecordResultAsync(work, result, cancellationToken);
        }
        finally
        {
            _activeUserId = null;
        }
    }

    private async Task RecordResultAsync(SyncWork work, ArchiveImportResult result, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var finished = DateTime.UtcNow;
        var current = database.WitseeCredentials.Where(item => item.UserId == work.UserId &&
            item.ProtectedToken == work.CredentialVersion);

        var updated = await current.Where(item => item.SyncRequestedAtUtc == work.RequestedAtUtc &&
                item.RecheckRequested == work.Recheck)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.LastSyncAttemptAtUtc, finished)
                .SetProperty(item => item.LastSyncResult, result).SetProperty(item => item.SyncRequestedAtUtc, (DateTime?)null)
                .SetProperty(item => item.RecheckRequested, false), cancellationToken);
        if (updated == 0)
        {
            // A request made during the import remains queued for the next run.
            await current.ExecuteUpdateAsync(update => update.SetProperty(item => item.LastSyncAttemptAtUtc, finished)
                .SetProperty(item => item.LastSyncResult, result), cancellationToken);
        }
    }

    private sealed record SyncWork(string UserId, string CredentialVersion, DateTime? RequestedAtUtc, bool Recheck);
}
