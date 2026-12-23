using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Data;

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

        var throws = session.Throws.Select(item => new ArchivedThrowDetails(
            ArchiveJson.Read<ThrowDto>(item.SummaryJson),
            item.CalculationJson is { } calculation ? ArchiveJson.Read<CalculationDto>(calculation) : null,
            item.VisualizationJson is { } visualization ? ArchiveJson.Read<VisualizationDto>(visualization) : null))
            .OrderBy(item => item.Summary.ThrowNumber).ThenBy(item => item.Summary.Id).ToList();

        return new ArchivedSessionDetails(ArchiveJson.Read<SessionDto>(session.SessionJson), throws);
    }
}

public sealed record ArchiveSummary(
    int Sessions, int Throws, DateTime? LastImportAtUtc, DateTime? LastSuccessfulImportAtUtc, bool LastImportIncomplete);

public sealed record ArchivedSessionDetails(SessionDto Session, IReadOnlyList<ArchivedThrowDetails> Throws);

public sealed record ArchivedThrowDetails(ThrowDto Summary, CalculationDto? Calculation, VisualizationDto? Visualization);
