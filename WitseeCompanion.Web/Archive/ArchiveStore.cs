using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Data;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Archive;

public sealed class ArchiveStore(CompanionDbContext database)
{
    public async Task<ArchiveSummary> ReadSummaryAsync(string userId, CancellationToken cancellationToken)
    {
        var sessions = await database.ArchivedSessions.CountAsync(item => item.UserId == userId, cancellationToken);
        var throws = await database.ArchivedThrows.CountAsync(item => item.UserId == userId, cancellationToken);
        var latest = await database.ArchiveSources.Where(item => item.UserId == userId)
            .OrderByDescending(item => item.LastImportAtUtc)
            .Select(item => new { item.LastImportAtUtc, item.LastImportIncomplete })
            .FirstOrDefaultAsync(cancellationToken);
        var lastSuccess = await database.ArchiveSources.Where(item => item.UserId == userId)
            .MaxAsync(item => item.LastSuccessfulImportAtUtc, cancellationToken);

        return new ArchiveSummary(sessions, throws, latest?.LastImportAtUtc, lastSuccess, latest?.LastImportIncomplete == true);
    }

    public Task<List<ArchivedSessionSummary>> ListSessionsAsync(string userId, CancellationToken cancellationToken) =>
        QuerySessions(userId).ToListAsync(cancellationToken);

    internal Task<List<ArchivedSessionSummary>> ListSessionsAsync(
        string userId, string sourceId, CancellationToken cancellationToken) =>
        SelectSummaries(database.ArchivedSessions.AsNoTracking()
            .Where(item => item.UserId == userId && item.SourceId == sourceId)).ToListAsync(cancellationToken);

    internal async Task<IReadOnlyList<ArchivedSessionEquipment>> ReadEquipmentAsync(
        string userId, string? sourceId, CancellationToken cancellationToken)
    {
        var rows = await database.ArchivedSessions.AsNoTracking().AsSplitQuery()
            .Where(session => session.UserId == userId && (sourceId == null || session.SourceId == sourceId))
            .Select(session => new
            {
                session.SourceId,
                session.SessionJson,
                Throws = session.Throws.Select(item => new { item.SummaryJson, item.CalculationJson }).ToList()
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new ArchivedSessionEquipment(
            row.SourceId, ArchiveJson.Read<SessionDto>(row.SessionJson),
            row.Throws.Select(item => ReadMeasurements(item.SummaryJson, item.CalculationJson))
                .OrderBy(item => item.ThrowNumber).ThenBy(item => item.Id).ToList())).ToList();
    }

    public async Task<ArchivedSessionSummary?> FindSummaryAsync(
        string userId, string? sourceId, long sessionId, CancellationToken cancellationToken)
    {
        var sessions = database.ArchivedSessions.AsNoTracking().Where(item => item.UserId == userId && item.SessionId == sessionId);
        if (sourceId is not null)
        {
            sessions = sessions.Where(item => item.SourceId == sourceId);
        }

        // Old links can omit the source when the Witsee identifier has only one match.
        var matches = await SelectSummaries(sessions).Take(2).ToListAsync(cancellationToken);
        return matches.Count == 1 ? matches[0] : null;
    }

    public async Task<IReadOnlyList<ThrowDto>> ReadMeasurementsAsync(
        string userId, string sourceId, long sessionId, CancellationToken cancellationToken)
    {
        var measurements = await SessionThrows(userId, sourceId, sessionId)
            .Select(item => new { item.SummaryJson, item.CalculationJson }).ToListAsync(cancellationToken);
        return measurements.Select(item => ReadMeasurements(item.SummaryJson, item.CalculationJson))
            .OrderBy(item => item.ThrowNumber).ThenBy(item => item.Id).ToList();
    }

    public async Task<ILookup<BaselineSessionKey, ThrowDto>> ReadBaselineMeasurementsAsync(
        string userId, CancellationToken cancellationToken)
    {
        var rows = await database.ArchivedThrows.AsNoTracking().Where(item => item.UserId == userId &&
            !database.BaselineExclusions.Any(exclusion => exclusion.UserId == userId &&
                exclusion.SourceId == item.SourceId && exclusion.SessionId == item.SessionId))
            .Select(item => new { item.SourceId, item.SessionId, item.SummaryJson, item.CalculationJson })
            .ToListAsync(cancellationToken);
        return rows.ToLookup(item => new BaselineSessionKey(item.SourceId, item.SessionId),
            item => ReadMeasurements(item.SummaryJson, item.CalculationJson));
    }

    internal async Task<ILookup<long, ThrowDto>> ReadSessionMeasurementsAsync(
        string userId, string sourceId, long[] sessionIds, CancellationToken cancellationToken)
    {
        var rows = await database.ArchivedThrows.AsNoTracking()
            .Where(item => item.UserId == userId && item.SourceId == sourceId && sessionIds.Contains(item.SessionId))
            .OrderBy(item => item.SessionId).ThenBy(item => item.ThrowId)
            .Select(item => new { item.SessionId, item.SummaryJson, item.CalculationJson })
            .ToListAsync(cancellationToken);
        return rows.ToLookup(item => item.SessionId, item => ReadMeasurements(item.SummaryJson, item.CalculationJson));
    }

    private static ThrowDto ReadMeasurements(string summary, string? calculation) =>
        ArchiveJson.Read<ThrowDto>(calculation is null ? summary : ArchiveJson.MergePayloads(summary, calculation));

    public async Task<ArchivedThrowDetails?> FindThrowAsync(
        string userId, string sourceId, long sessionId, long throwId, bool includeVisualization,
        CancellationToken cancellationToken)
    {
        var item = await SessionThrows(userId, sourceId, sessionId).Where(record => record.ThrowId == throwId)
            .Select(record => new
            {
                record.SummaryJson,
                record.CalculationJson,
                VisualizationJson = includeVisualization ? record.VisualizationJson : null
            }).SingleOrDefaultAsync(cancellationToken);

        return item is null ? null : ReadThrow(item.SummaryJson, item.CalculationJson, item.VisualizationJson);
    }

    private IQueryable<ArchivedSessionSummary> QuerySessions(string userId) =>
        SelectSummaries(database.ArchivedSessions.AsNoTracking().Where(item => item.UserId == userId));

    private static IQueryable<ArchivedSessionSummary> SelectSummaries(IQueryable<ArchivedSession> sessions) =>
        sessions.Select(item => new ArchivedSessionSummary(item.SourceId, ArchiveJson.Read<SessionDto>(item.SessionJson),
            item.Throws.Count, !item.HasDetails || !item.ThrowsComplete || item.Throws.Any(t => t.CalculationIncomplete)));

    private IQueryable<ArchivedThrow> SessionThrows(string userId, string sourceId, long sessionId) =>
        database.ArchivedThrows.AsNoTracking().Where(item => item.UserId == userId &&
            item.SourceId == sourceId && item.SessionId == sessionId);

    public async Task<ArchivedSessionDetails?> ReadSessionAsync(
        string userId, string sourceId, long sessionId, CancellationToken cancellationToken)
    {
        var session = await database.ArchivedSessions.AsNoTracking().Include(item => item.Throws)
            .SingleOrDefaultAsync(item => item.UserId == userId && item.SourceId == sourceId && item.SessionId == sessionId,
                cancellationToken);
        if (session is null)
        {
            return null;
        }

        var throws = session.Throws.Select(item => ReadThrow(item.SummaryJson, item.CalculationJson, item.VisualizationJson))
            .OrderBy(item => item.Summary.ThrowNumber).ThenBy(item => item.Summary.Id).ToList();

        return new ArchivedSessionDetails(ArchiveJson.Read<SessionDto>(session.SessionJson), throws);
    }

    private static ArchivedThrowDetails ReadThrow(string summary, string? calculation, string? visualization) => new(
        ArchiveJson.Read<ThrowDto>(summary),
        calculation is null ? null : ArchiveJson.Read<CalculationDto>(calculation),
        visualization is null ? null : ArchiveJson.Read<VisualizationDto>(visualization));
}

public sealed record ArchiveSummary(
    int Sessions, int Throws, DateTime? LastImportAtUtc, DateTime? LastSuccessfulImportAtUtc, bool LastImportIncomplete);

public sealed record ArchivedSessionSummary(string SourceId, SessionDto Session, int ThrowCount, bool Partial);
internal sealed record ArchivedSessionEquipment(string SourceId, SessionDto Session, IReadOnlyList<ThrowDto> Throws);

public sealed record ArchivedSessionDetails(SessionDto Session, IReadOnlyList<ArchivedThrowDetails> Throws);

public sealed record ArchivedThrowDetails(ThrowDto Summary, CalculationDto? Calculation, VisualizationDto? Visualization);
