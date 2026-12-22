using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using WitseeCompanion.Api;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Accounts;

namespace WitseeCompanion.Web.Sessions;

public sealed class SessionThrowReader(IHostApplicationLifetime lifetime) : IDisposable
{
    private const int MaxCachedThrows = 20_000;
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = MaxCachedThrows });
    private readonly SemaphoreSlim _requests = new(4);
    private readonly ConcurrentDictionary<(string UserId, string TokenVersion, long SessionId),
        Lazy<Task<SessionThrows>>> _pending = new();

    internal async Task<SessionThrows> ReadAsync(
        string userId, WitseeTokenSnapshot credential, long sessionId,
        WitseeCompanionService companionService, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = (userId, credential.Version, sessionId);
        if (_cache.TryGetValue<SessionThrows>(key, out var cached) && cached is not null)
        {
            return cached;
        }

        var pending = _pending.GetOrAdd(key, _ => new Lazy<Task<SessionThrows>>(LoadAsync));
        return await pending.Value.WaitAsync(cancellationToken);

        async Task<SessionThrows> LoadAsync()
        {
            try
            {
                if (_cache.TryGetValue<SessionThrows>(key, out var filled) && filled is not null)
                {
                    return filled;
                }

                // This fetch can serve several pages. A browser disconnect cancels only its own wait.
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                await _requests.WaitAsync(timeout.Token);
                try
                {
                    var page = await companionService.GetSessionThrowPage(sessionId, credential.Token, timeout.Token);
                    var throws = page.Items
                        .Where(item => item.Id > 0 && (item.BowlingSessionId == 0 || item.BowlingSessionId == sessionId))
                        .OrderBy(item => item.ThrowNumber).ThenBy(item => item.Id).ToList();
                    var result = new SessionThrows(throws,
                        !string.IsNullOrEmpty(page.NextCursor) || page.TotalCount > throws.Count || page.Items.Count != throws.Count);
                    var size = Math.Max(1, throws.Count);
                    if (size <= MaxCachedThrows && !timeout.IsCancellationRequested)
                    {
                        _cache.Set(key, result, new MemoryCacheEntryOptions
                        {
                            Size = size,
                            AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30)
                        });
                    }

                    return result;
                }
                finally
                {
                    _requests.Release();
                }
            }
            finally
            {
                _pending.TryRemove(key, out _);
            }
        }
    }

    public void Dispose()
    {
        _cache.Dispose();
        _requests.Dispose();
    }
}

public sealed record SessionThrows(IReadOnlyList<ThrowDto> Items, bool Partial);
