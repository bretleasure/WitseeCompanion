using WitseeCompanion.Models;
using WitseeCompanion.Web.Archive;

namespace WitseeCompanion.Web.Sessions;

public sealed class SessionBrowser(ArchiveStore archive, BaselinePreferences baselinePreferences)
{
    public async Task<IReadOnlyList<SessionSummary>> ListAsync(string userId, CancellationToken cancellationToken)
    {
        var sessions = await archive.ListSessionsAsync(userId, cancellationToken);
        return sessions.Select(SessionSummary.FromArchive)
            .OrderByDescending(session => session.Date)
            .ThenByDescending(session => session.Id)
            .ThenBy(session => session.SourceId, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<SessionSummary?> FindSummaryAsync(
        string userId, string? sourceId, long sessionId, CancellationToken cancellationToken)
    {
        var session = await archive.FindSummaryAsync(userId, sourceId, sessionId, cancellationToken);
        return session is null ? null : SessionSummary.FromArchive(session);
    }

    public async Task<SessionOverview?> FindAsync(
        string userId, string? sourceId, long sessionId, CancellationToken cancellationToken)
    {
        var session = await archive.FindSummaryAsync(userId, sourceId, sessionId, cancellationToken);
        if (session is null)
        {
            return null;
        }

        var throws = await archive.ReadMeasurementsAsync(userId, session.SourceId, sessionId, cancellationToken);
        var libraryKeysByCatalogId = BallKey.FindLibraryKeysByCatalogId(throws);
        return new SessionOverview(SessionSummary.FromArchive(session), SessionBall.FromWitsee(session.Session, throws, libraryKeysByCatalogId))
        {
            Throws = throws,
            LibraryKeysByCatalogId = libraryKeysByCatalogId,
            Partial = session.Partial
        };
    }

    public async Task<ThrowOverview?> FindThrowAsync(
        string userId, string? sourceId, long sessionId, long throwId, bool includeVisualization,
        CancellationToken cancellationToken)
    {
        var session = await FindSummaryAsync(userId, sourceId, sessionId, cancellationToken);
        if (session is null)
        {
            return null;
        }

        var item = await archive.FindThrowAsync(userId, session.SourceId, sessionId, throwId, includeVisualization, cancellationToken);
        return item is null ? null : new ThrowOverview(session, item.Summary, item.Calculation, item.Visualization);
    }

    public async Task<BaselineDashboard> ReadBaselineAsync(string userId, CancellationToken cancellationToken)
    {
        var excluded = await baselinePreferences.ReadExcludedAsync(userId, cancellationToken);
        var sessions = await archive.ListSessionsAsync(userId, cancellationToken);
        var included = sessions.Where(session => !excluded.Contains(new BaselineSessionKey(session.SourceId, session.Session.Id)))
            .OrderBy(session => (session.Session.CreatedAt ?? session.Session.EndedAt).HasValue ? 0 : 1)
            .ThenBy(session => session.Session.CreatedAt ?? session.Session.EndedAt)
            .ThenBy(session => session.Session.Id)
            .ThenBy(session => session.SourceId, StringComparer.Ordinal)
            .ToList();

        var measurements = await archive.ReadBaselineMeasurementsAsync(userId, cancellationToken);
        var history = included.Select(session =>
        {
            var key = new BaselineSessionKey(session.SourceId, session.Session.Id);
            return (SessionSummary.FromArchive(session), (IReadOnlyList<ThrowDto>)measurements[key].ToList());
        }).ToList();

        return BaselineDashboard.ForHistory(history, included.Count, included.Any(session => session.Partial));
    }
}

public sealed record SessionSummary(string SourceId, long Id, string Name, DateTimeOffset? Date, int ThrowCount)
{
    public string ThrowCountLabel => ThrowCount == 1 ? "1 throw" : $"{ThrowCount} throws";

    internal static SessionSummary FromArchive(ArchivedSessionSummary session) => new(
        session.SourceId, session.Session.Id,
        string.IsNullOrWhiteSpace(session.Session.Name) ? "Untitled session" : session.Session.Name,
        session.Session.CreatedAt ?? session.Session.EndedAt, session.ThrowCount);
}

public sealed record ThrowOverview(
    SessionSummary Session, ThrowDto Summary, CalculationDto? Calculation, VisualizationDto? Visualization);

public sealed record SessionOverview(SessionSummary Summary, IReadOnlyList<SessionBall> Balls)
{
    public IReadOnlyList<ThrowDto> Throws { get; init; } = [];
    internal IReadOnlyDictionary<long, BallKey>? LibraryKeysByCatalogId { get; init; }
    public bool Partial { get; init; }
}
