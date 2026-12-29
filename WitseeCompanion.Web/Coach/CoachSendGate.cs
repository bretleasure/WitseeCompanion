using System.Collections.Concurrent;

namespace WitseeCompanion.Web.Coach;

public sealed class CoachSendGate
{
    private readonly ConcurrentDictionary<(string UserId, string SourceId, long SessionId), byte> _sending = new();

    internal bool TryEnter(string userId, string sourceId, long sessionId) =>
        _sending.TryAdd((userId, sourceId, sessionId), 0);

    internal void Leave(string userId, string sourceId, long sessionId) =>
        _sending.TryRemove((userId, sourceId, sessionId), out _);
}
