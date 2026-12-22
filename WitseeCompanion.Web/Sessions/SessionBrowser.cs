using System.Net;
using System.Security.Cryptography;
using Refit;
using WitseeCompanion.Api;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Accounts;

namespace WitseeCompanion.Web.Sessions;

public sealed class SessionBrowser(WitseeCredentialService credentials, WitseeCompanionService companionService)
{
    public Task<SessionReadResult<IReadOnlyList<SessionSummary>>> ListAsync(string userId, CancellationToken cancellationToken)
    {
        return ReadAsync<IReadOnlyList<SessionSummary>>(userId, async token =>
        {
            var sessions = await companionService.GetSessionSummaries(token, cancellationToken);
            return sessions.Select(SessionSummary.FromWitsee)
                .OrderByDescending(session => session.Date)
                .ThenByDescending(session => session.Id)
                .ToList();
        }, cancellationToken);
    }

    public Task<SessionReadResult<SessionOverview>> FindAsync(string userId, long sessionId, CancellationToken cancellationToken)
    {
        return ReadAsync<SessionOverview>(userId, async token =>
        {
            var session = await companionService.GetSessionSummary(sessionId, token, cancellationToken);
            if (session?.Id != sessionId)
            {
                return null;
            }

            var throws = (await companionService.GetSessionThrows(sessionId, token, cancellationToken))
                .Where(item => item.Id > 0 && (item.BowlingSessionId == 0 || item.BowlingSessionId == sessionId))
                .OrderBy(item => item.ThrowNumber)
                .ThenBy(item => item.Id)
                .ToList();
            return new SessionOverview(SessionSummary.FromWitsee(session), SessionBall.FromWitsee(session, throws))
            {
                Throws = throws
            };
        }, cancellationToken);
    }

    private async Task<SessionReadResult<T>> ReadAsync<T>(
        string userId, Func<string, Task<T?>> read, CancellationToken cancellationToken) where T : class
    {
        string? token;
        try
        {
            token = await credentials.GetTokenAsync(userId, cancellationToken);
        }
        catch (CryptographicException)
        {
            return new(null, SessionReadIssue.UnreadableToken);
        }

        if (token is null)
        {
            return new(null, SessionReadIssue.MissingToken);
        }

        try
        {
            var value = await read(token);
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

public sealed record SessionOverview(SessionSummary Summary, IReadOnlyList<SessionBall> Balls)
{
    public IReadOnlyList<ThrowDto> Throws { get; init; } = [];
}
