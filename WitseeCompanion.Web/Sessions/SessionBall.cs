using WitseeCompanion.Models;

namespace WitseeCompanion.Web.Sessions;

public readonly record struct BallKey(bool IsUserBall, long Id)
{
    public string Kind => IsUserBall ? "library" : "catalog";

    public static BallKey? Parse(string kind, long id) => (kind, id) switch
    {
        ("library", > 0) => new BallKey(true, id),
        ("catalog", > 0) => new BallKey(false, id),
        _ => null
    };

    internal static BallKey? FromThrow(CalculationDto item)
    {
        if (item.UserBallId is > 0)
        {
            return new BallKey(true, item.UserBallId.Value);
        }

        return item.BallId is > 0 ? new BallKey(false, item.BallId.Value) : null;
    }
}

public sealed record SessionBall(BallKey? Key, string Name)
{
    internal static IReadOnlyList<SessionBall> FromWitsee(SessionDto session, IEnumerable<ThrowDto> throws)
    {
        var throwList = throws.ToList();
        var libraryKeysByCatalogId = throwList
            .Where(item => item.UserBallId is > 0 && item.BallId is > 0)
            .GroupBy(item => item.BallId!.Value)
            .Select(group => (CatalogId: group.Key, LibraryIds: group.Select(item => item.UserBallId!.Value).Distinct().Take(2).ToArray()))
            .Where(item => item.LibraryIds.Length == 1)
            .ToDictionary(item => item.CatalogId, item => new BallKey(true, item.LibraryIds[0]));

        var identified = new Dictionary<BallKey, string?>();
        var unkeyedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var observedCatalogIds = new HashSet<long>();

        foreach (var item in throwList)
        {
            var name = string.IsNullOrWhiteSpace(item.UserBallName) ? null : item.UserBallName.Trim();
            if (BallKey.FromThrow(item) is { } key)
            {
                if (!key.IsUserBall && libraryKeysByCatalogId.TryGetValue(key.Id, out var libraryKey))
                {
                    key = libraryKey;
                }

                if (!identified.TryGetValue(key, out var knownName) || knownName is null)
                {
                    identified[key] = name;
                }

                if (item.BallId is > 0)
                {
                    observedCatalogIds.Add(item.BallId.Value);
                }
            }
            else
            {
                unkeyedNames.Add(name ?? "Unknown ball");
            }
        }

        var libraryIds = (session.UserBallsIds ?? []).Where(id => id > 0).ToList();
        foreach (var id in libraryIds)
        {
            identified.TryAdd(new BallKey(true, id), null);
        }

        if (libraryIds.Count == 0)
        {
            foreach (var id in (session.BallsIds ?? []).Where(id => id > 0 && !observedCatalogIds.Contains(id)))
            {
                identified.TryAdd(new BallKey(false, id), null);
            }
        }

        var balls = identified.Select(pair =>
                new SessionBall(pair.Key, pair.Value ?? $"Ball #{pair.Key.Id}"))
            .Concat(unkeyedNames.Select(name => new SessionBall(null, name)))
            .OrderBy(ball => ball.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return balls.Count == 0 ? [new SessionBall(null, "Unknown ball")] : balls;
    }
}
