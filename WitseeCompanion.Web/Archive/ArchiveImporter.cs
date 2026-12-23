using System.Net;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Refit;
using WitseeCompanion.Api;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Accounts;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Archive;

public enum ArchiveImportResult
{
    Complete,
    Partial,
    MissingToken,
    UnreadableToken,
    RejectedToken,
    ConnectionChanged,
    WitseeUnavailable,
    StorageUnavailable
}

public sealed class ArchiveImporter(
    CompanionDbContext database, WitseeCredentialService credentials, WitseeCompanionService witsee)
{
    internal async Task<ArchiveImportResult> ImportAsync(
        string userId, string expectedVersion, bool recheck, CancellationToken cancellationToken)
    {
        try
        {
            var credential = await credentials.ReadTokenAsync(userId, cancellationToken);
            if (credential is null)
            {
                return ArchiveImportResult.MissingToken;
            }

            if (credential.Version != expectedVersion)
            {
                return ArchiveImportResult.ConnectionChanged;
            }

            var source = await GetSourceAsync(userId, credential.Version, cancellationToken);
            if (source is null)
            {
                return ArchiveImportResult.ConnectionChanged;
            }

            var result = await ImportSourceAsync(source, credential, recheck, cancellationToken);
            var finishedAt = DateTime.UtcNow;
            source.LastImportAtUtc = finishedAt;
            source.LastImportIncomplete = result != ArchiveImportResult.Complete;
            if (result == ArchiveImportResult.Complete)
            {
                source.LastSuccessfulImportAtUtc = finishedAt;
            }

            await database.SaveChangesAsync(cancellationToken);
            return result;
        }
        catch (CryptographicException)
        {
            return ArchiveImportResult.UnreadableToken;
        }
        catch (DbUpdateConcurrencyException)
        {
            return ArchiveImportResult.ConnectionChanged;
        }
        catch (DbUpdateException)
        {
            return ArchiveImportResult.StorageUnavailable;
        }
    }

    private async Task<ArchiveSource?> GetSourceAsync(string userId, string version, CancellationToken cancellationToken)
    {
        var saved = await database.WitseeCredentials.SingleOrDefaultAsync(
            item => item.UserId == userId && item.ProtectedToken == version, cancellationToken);
        if (saved is null)
        {
            return null;
        }

        if (saved.ArchiveSourceId is { } sourceId)
        {
            return await database.ArchiveSources.FindAsync([userId, sourceId], cancellationToken);
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var firstSource = !await database.ArchiveSources.AnyAsync(item => item.UserId == userId, cancellationToken);
        var source = new ArchiveSource { UserId = userId, Id = Guid.NewGuid().ToString("N") };
        database.ArchiveSources.Add(source);
        saved.ArchiveSourceId = source.Id;
        await database.SaveChangesAsync(cancellationToken);

        if (firstSource)
        {
            await database.BaselineExclusions.Where(item => item.UserId == userId && item.SourceId == "")
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.SourceId, source.Id), cancellationToken);
            await database.BallPhotos.Where(item => item.UserId == userId && item.SourceId == "")
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.SourceId, source.Id), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return source;
    }

    private async Task<ArchiveImportResult> ImportSourceAsync(
        ArchiveSource source, WitseeTokenSnapshot credential, bool recheck, CancellationToken cancellationToken)
    {
        try
        {
            var listing = await TryReadAsync(() => witsee.GetSessionSummaryList(credential.Token, cancellationToken),
                cancellationToken, requireListAccess: true);
            if (listing is null)
            {
                return ArchiveImportResult.WitseeUnavailable;
            }

            var partial = listing.Partial;
            foreach (var summary in listing.Items)
            {
                if (!await IsCurrentAsync(source, credential.Version, cancellationToken))
                {
                    return ArchiveImportResult.ConnectionChanged;
                }

                if (summary.Id <= 0)
                {
                    partial = true;
                    continue;
                }

                partial |= !await ImportSessionAsync(source, summary, credential, recheck, cancellationToken);
            }

            if (!await IsCurrentAsync(source, credential.Version, cancellationToken))
            {
                return ArchiveImportResult.ConnectionChanged;
            }

            return partial ? ArchiveImportResult.Partial : ArchiveImportResult.Complete;
        }
        catch (ApiException exception) when (IsRejected(exception))
        {
            return ArchiveImportResult.RejectedToken;
        }
    }

    private async Task<bool> ImportSessionAsync(
        ArchiveSource source, SessionDto summary, WitseeTokenSnapshot credential, bool recheck, CancellationToken cancellationToken)
    {
        var discoveryJson = ArchiveJson.Write(summary);
        var session = await database.ArchivedSessions.FindAsync(
            [source.UserId, source.Id, summary.Id], cancellationToken);
        if (session is null)
        {
            session = new ArchivedSession
            {
                UserId = source.UserId,
                SourceId = source.Id,
                SessionId = summary.Id,
                DiscoveryJson = discoveryJson,
                SessionJson = discoveryJson
            };
            database.ArchivedSessions.Add(session);
        }

        var summaryChanged = session.DiscoveryJson != discoveryJson;
        if (summaryChanged || recheck || !session.HasDetails || !session.ThrowsComplete)
        {
            session.DiscoveryJson = discoveryJson;
            session.SessionJson = ArchiveJson.Merge(session.SessionJson, summary);
            session.ThrowsComplete = false;
            await database.SaveChangesAsync(cancellationToken);

            if (summaryChanged || recheck || !session.HasDetails)
            {
                var detail = await TryReadAsync(() => witsee.GetSessionSummary(summary.Id, credential.Token, cancellationToken),
                    cancellationToken);
                session.HasDetails = detail?.Id == summary.Id;
                if (session.HasDetails && detail is not null)
                {
                    session.SessionJson = ArchiveJson.Merge(session.SessionJson, detail);
                }
            }

            var listing = await TryReadAsync(() => witsee.GetSessionThrowList(summary.Id, credential.Token, cancellationToken),
                cancellationToken);
            if (listing is not null)
            {
                var valid = listing.Items.Where(item => item.Id > 0 && BelongsToSession(item.BowlingSessionId, summary.Id)).ToList();
                var reportedCount = Math.Max(summary.ThrowsCount, ArchiveJson.Read<SessionDto>(session.SessionJson).ThrowsCount);
                foreach (var item in valid)
                {
                    await SaveThrowSummaryAsync(session, item, recheck, cancellationToken);
                }

                session.ThrowsComplete = !listing.Partial && valid.Count == listing.Items.Count && valid.Count >= reportedCount;
            }

            await database.SaveChangesAsync(cancellationToken);
        }

        var pending = await database.ArchivedThrows.Where(item => item.UserId == source.UserId &&
            item.SourceId == source.Id && item.SessionId == summary.Id && (item.CalculationIncomplete || item.VisualizationIncomplete))
            .Select(item => item.ThrowId).ToListAsync(cancellationToken);
        var complete = session.HasDetails && session.ThrowsComplete;
        database.Entry(session).State = EntityState.Detached;

        foreach (var throwId in pending)
        {
            if (!await IsCurrentAsync(source, credential.Version, cancellationToken))
            {
                return false;
            }

            var item = await database.ArchivedThrows.FindAsync(
                [source.UserId, source.Id, summary.Id, throwId], cancellationToken);
            if (item is not null)
            {
                complete &= await ImportThrowDetailsAsync(item, credential.Token, cancellationToken);
                database.Entry(item).State = EntityState.Detached;
            }
        }

        return complete;
    }

    private async Task SaveThrowSummaryAsync(
        ArchivedSession session, ThrowDto summary, bool recheck, CancellationToken cancellationToken)
    {
        var item = await database.ArchivedThrows.FindAsync(
            [session.UserId, session.SourceId, session.SessionId, summary.Id], cancellationToken);
        if (item is null)
        {
            item = new ArchivedThrow
            {
                UserId = session.UserId,
                SourceId = session.SourceId,
                SessionId = session.SessionId,
                ThrowId = summary.Id,
                SummaryJson = ArchiveJson.Write(summary)
            };
            database.ArchivedThrows.Add(item);
        }
        else
        {
            var summaryJson = ArchiveJson.Merge(item.SummaryJson, summary);
            if (recheck || item.SummaryJson != summaryJson)
            {
                item.SummaryJson = summaryJson;
                item.CalculationIncomplete = true;
                item.VisualizationIncomplete = true;
            }
        }

        await database.SaveChangesAsync(cancellationToken);
        database.Entry(item).State = EntityState.Detached;
    }

    private async Task<bool> ImportThrowDetailsAsync(ArchivedThrow item, string token, CancellationToken cancellationToken)
    {
        if (item.CalculationIncomplete)
        {
            var calculation = await TryReadAsync(() => witsee.GetThrowCalculation(item.ThrowId, token, cancellationToken),
                cancellationToken);
            if (calculation?.Id == item.ThrowId && BelongsToSession(calculation.BowlingSessionId, item.SessionId))
            {
                item.CalculationJson = item.CalculationJson is { } saved
                    ? ArchiveJson.Merge(saved, calculation)
                    : ArchiveJson.Write(calculation);
                item.CalculationIncomplete = false;
                await database.SaveChangesAsync(cancellationToken);
            }
        }

        if (item.VisualizationIncomplete)
        {
            var visualization = await TryReadAsync(() => witsee.GetThrowVisualization(item.ThrowId, token, cancellationToken),
                cancellationToken);
            var throwNumber = ArchiveJson.Read<ThrowDto>(item.SummaryJson).ThrowNumber;
            if (visualization?.Values is { Length: > 0 } samples &&
                BelongsToSession(visualization.BowlingSessionId, item.SessionId) &&
                (visualization.CalculationsOutputId is null or 0 || visualization.CalculationsOutputId == item.ThrowId) &&
                (visualization.ThrowNumber == 0 || throwNumber == 0 || visualization.ThrowNumber == throwNumber))
            {
                var usableSamples = samples.Count(HasPosition);
                if (usableSamples > 0 && usableSamples >= item.VisualizationSampleCount)
                {
                    item.VisualizationJson = ArchiveJson.Write(visualization);
                    item.VisualizationSampleCount = usableSamples;
                    item.VisualizationIncomplete = false;
                    await database.SaveChangesAsync(cancellationToken);
                }
            }
        }

        return !item.CalculationIncomplete && !item.VisualizationIncomplete;
    }

    private Task<bool> IsCurrentAsync(ArchiveSource source, string version, CancellationToken cancellationToken) =>
        database.WitseeCredentials.AnyAsync(item => item.UserId == source.UserId && item.ArchiveSourceId == source.Id &&
            item.ProtectedToken == version, cancellationToken);

    private static bool BelongsToSession(long reportedSessionId, long sessionId) =>
        reportedSessionId == 0 || reportedSessionId == sessionId;

    private static bool HasPosition(VisualizationData? sample) =>
        sample?.ReportedPositionX is { } x && sample.ReportedPositionY is { } y && sample.ReportedPositionZ is { } z &&
        double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z);

    private static bool IsRejected(ApiException exception) =>
        exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

    private static async Task<T?> TryReadAsync<T>(
        Func<Task<T>> read, CancellationToken cancellationToken, bool requireListAccess = false) where T : class
    {
        try
        {
            return await read();
        }
        catch (ApiException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized ||
            requireListAccess && exception.StatusCode == HttpStatusCode.Forbidden)
        {
            throw;
        }
        catch (Exception exception) when (exception is ApiExceptionBase or InvalidDataException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}
