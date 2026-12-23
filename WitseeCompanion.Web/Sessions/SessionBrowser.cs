using System.Net;
using System.Security.Cryptography;
using Refit;
using WitseeCompanion.Api;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Accounts;

namespace WitseeCompanion.Web.Sessions;

public sealed class SessionBrowser(
    WitseeCredentialService credentials, WitseeCompanionService companionService,
    SessionThrowReader throwsReader, BaselinePreferences baselinePreferences)
{
    public Task<SessionReadResult<SessionListOverview>> ListAsync(string userId, CancellationToken cancellationToken)
    {
        return ReadAsync<SessionListOverview>(userId, async credential =>
        {
            var listing = await companionService.GetSessionSummaryList(credential.Token, cancellationToken);
            var sessions = listing.Items.Select(SessionSummary.FromWitsee)
                .OrderByDescending(session => session.Date)
                .ThenByDescending(session => session.Id)
                .ToList();
            return new SessionListOverview(sessions, listing.Partial);
        }, cancellationToken);
    }

    public Task<SessionReadResult<SessionSummary>> FindSummaryAsync(string userId, long sessionId, CancellationToken cancellationToken)
    {
        return ReadAsync<SessionSummary>(userId, async credential =>
        {
            var session = await companionService.GetSessionSummary(sessionId, credential.Token, cancellationToken);
            return session?.Id == sessionId ? SessionSummary.FromWitsee(session) : null;
        }, cancellationToken);
    }

    public Task<SessionReadResult<SessionOverview>> FindAsync(string userId, long sessionId, CancellationToken cancellationToken)
    {
        return ReadAsync(userId, credential => LoadSessionAsync(userId, sessionId, credential, cancellationToken), cancellationToken);
    }

    public Task<SessionReadResult<ThrowOverview>> FindThrowAsync(
        string userId, long sessionId, long throwId, bool includeVisualization, CancellationToken cancellationToken)
    {
        return ReadAsync<ThrowOverview>(userId, async credential =>
        {
            var overview = await LoadSessionAsync(userId, sessionId, credential, cancellationToken);
            if (overview is null)
            {
                return null;
            }

            var item = overview.Throws.FirstOrDefault(item => item.Id == throwId);
            if (item is null)
            {
                return overview.Partial
                    ? throw new InvalidDataException("Witsee did not provide the complete throw list for this session.")
                    : null;
            }

            var calculationRequest = ReadWitseeAsync<CalculationDto>(async () =>
            {
                var result = await companionService.GetThrowCalculation(throwId, credential.Token, cancellationToken);
                return result?.Id == throwId && BelongsToSession(result.BowlingSessionId, sessionId) ? result : null;
            }, cancellationToken);
            if (!includeVisualization)
            {
                return new ThrowOverview(overview.Summary, item, (await calculationRequest).Value, null);
            }

            var visualizationRequest = ReadWitseeAsync<VisualizationDto>(async () =>
            {
                var result = await companionService.GetThrowVisualization(throwId, credential.Token, cancellationToken);
                return result is not null &&
                    BelongsToSession(result.BowlingSessionId, sessionId) &&
                    (result.CalculationsOutputId is null or 0 || result.CalculationsOutputId == throwId) &&
                    (result.ThrowNumber == 0 || item.ThrowNumber == 0 || result.ThrowNumber == item.ThrowNumber)
                    ? result
                    : null;
            }, cancellationToken);

            await Task.WhenAll(calculationRequest, visualizationRequest);
            return new ThrowOverview(overview.Summary, item, (await calculationRequest).Value, (await visualizationRequest).Value);
        }, cancellationToken);
    }

    private async Task<SessionOverview?> LoadSessionAsync(
        string userId, long sessionId, WitseeTokenSnapshot credential, CancellationToken cancellationToken)
    {
        var session = await companionService.GetSessionSummary(sessionId, credential.Token, cancellationToken);
        if (session?.Id != sessionId)
        {
            return null;
        }

        var throws = await throwsReader.ReadAsync(userId, credential, sessionId, companionService, cancellationToken);
        return new SessionOverview(SessionSummary.FromWitsee(session), SessionBall.FromWitsee(session, throws.Items))
        {
            Throws = throws.Items,
            Partial = throws.Partial || session.ThrowsCount > throws.Items.Count
        };
    }

    public Task<SessionReadResult<BaselineDashboard>> ReadBaselineAsync(string userId, CancellationToken cancellationToken)
    {
        return ReadAsync<BaselineDashboard>(userId, async credential =>
        {
            var excluded = await baselinePreferences.ReadExcludedAsync(userId, cancellationToken);
            var listing = await companionService.GetSessionSummaryList(credential.Token, cancellationToken);
            var included = listing.Items.Select(SessionSummary.FromWitsee)
                .Where(session => session.Id > 0 && !excluded.Contains(session.Id))
                .OrderBy(session => session.Date.HasValue ? 0 : 1)
                .ThenBy(session => session.Date)
                .ThenBy(session => session.Id)
                .ToList();

            var results = new SessionThrows?[included.Count];
            await Parallel.ForEachAsync(Enumerable.Range(0, included.Count), new ParallelOptions
            {
                MaxDegreeOfParallelism = 4,
                CancellationToken = cancellationToken
            }, async (index, requestCancellation) =>
            {
                var result = await ReadWitseeAsync<SessionThrows>(async () => await throwsReader.ReadAsync(
                    userId, credential, included[index].Id, companionService, requestCancellation), requestCancellation);
                results[index] = result.Value;
            });

            var partial = listing.Partial;
            var available = new List<(SessionSummary Summary, IReadOnlyList<ThrowDto> Throws)>(included.Count);
            for (var index = 0; index < included.Count; index++)
            {
                if (results[index] is not { } throws)
                {
                    partial = true;
                    continue;
                }

                var summary = included[index];
                partial |= throws.Partial || summary.ThrowCount > throws.Items.Count;
                available.Add((summary, throws.Items));
            }

            return BaselineDashboard.ForHistory(available, included.Count, partial);
        }, cancellationToken);
    }

    private static bool BelongsToSession(long reportedSessionId, long sessionId) =>
        reportedSessionId == 0 || reportedSessionId == sessionId;

    private async Task<SessionReadResult<T>> ReadAsync<T>(
        string userId, Func<WitseeTokenSnapshot, Task<T?>> read, CancellationToken cancellationToken) where T : class
    {
        WitseeTokenSnapshot? credential;
        try
        {
            credential = await credentials.ReadTokenAsync(userId, cancellationToken);
        }
        catch (CryptographicException)
        {
            return new(null, SessionReadIssue.UnreadableToken);
        }

        if (credential is null)
        {
            return new(null, SessionReadIssue.MissingToken);
        }

        return await ReadWitseeAsync(() => read(credential), cancellationToken);
    }

    private static async Task<SessionReadResult<T>> ReadWitseeAsync<T>(
        Func<Task<T?>> read, CancellationToken cancellationToken) where T : class
    {
        try
        {
            var value = await read();
            return new(value, value is null ? SessionReadIssue.NotFound : null);
        }
        catch (ApiException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new(null, SessionReadIssue.RejectedToken);
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return new(null, SessionReadIssue.NotFound);
        }
        catch (Exception ex) when (ex is ApiExceptionBase or InvalidDataException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(null, SessionReadIssue.Unavailable);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(null, SessionReadIssue.Unavailable);
        }
    }
}

public sealed record SessionReadResult<T>(T? Value, SessionReadIssue? Issue) where T : class;

public enum SessionReadIssue
{
    MissingToken,
    UnreadableToken,
    RejectedToken,
    NotFound,
    Unavailable
}

public sealed record SessionSummary(long Id, string Name, DateTimeOffset? Date, int ThrowCount)
{
    public string ThrowCountLabel => ThrowCount == 1 ? "1 throw" : $"{ThrowCount} throws";

    internal static SessionSummary FromWitsee(SessionDto session) => new(
        session.Id,
        string.IsNullOrWhiteSpace(session.Name) ? "Untitled session" : session.Name,
        session.CreatedAt ?? session.EndedAt,
        session.ThrowsCount);
}

public sealed record ThrowOverview(
    SessionSummary Session, ThrowDto Summary, CalculationDto? Calculation, VisualizationDto? Visualization);

public sealed record SessionListOverview(IReadOnlyList<SessionSummary> Sessions, bool Partial);

public sealed record SessionOverview(SessionSummary Summary, IReadOnlyList<SessionBall> Balls)
{
    public IReadOnlyList<ThrowDto> Throws { get; init; } = [];
    public bool Partial { get; init; }
}
