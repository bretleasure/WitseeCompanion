using WitseeCompanion.Web.Measurements;

namespace WitseeCompanion.Web.Sessions;

public sealed record SessionCardStat(string Key, string? Value, string? Unit);

public sealed record SessionCardMetric(string Key, string Title, ThrowColumn? AveragedColumn = null)
{
    public string? InitialValue(SessionSummary session) =>
        AveragedColumn is null ? session.ThrowCount.ToString() : null;

    internal SessionCardStat Read(SessionOverview session, UnitSystem units)
    {
        if (AveragedColumn is not { } column)
        {
            return new SessionCardStat(Key, InitialValue(session.Summary), null);
        }

        var unit = column.GetDisplayUnit(units);
        var average = MeasurementAverage.Calculate(session.Throws.Select(column.ReadMeasurement));
        return new SessionCardStat(Key, unit.Format(average), unit.UseFeetAndInches ? null : unit.Symbol);
    }
}

public static class SessionCardStats
{
    public static IReadOnlyList<SessionCardMetric> Available { get; } =
    [
        new("throw-count", "Throws"),
        .. ThrowColumns.Available.Where(column => column.Measure is not null)
            .Select(column => new SessionCardMetric(column.Key, AverageTitle(column), column))
    ];

    private static readonly IReadOnlyDictionary<string, SessionCardMetric> ByKey =
        Available.ToDictionary(metric => metric.Key, StringComparer.Ordinal);

    public static IReadOnlyList<SessionCardMetric> DefaultMetrics { get; } =
        Select(["throw-count", "release-rpm", "release-speed"]);

    public static IReadOnlyList<SessionCardMetric> Select(IEnumerable<string> keys) =>
        keys.Distinct(StringComparer.Ordinal).Where(ByKey.ContainsKey).Select(key => ByKey[key]).ToList();

    private static string AverageTitle(ThrowColumn metric) => metric.Key switch
    {
        "release-rpm" => "Avg. RPM",
        "release-speed" => "Avg. Speed",
        _ => $"Avg. {metric.Label}"
    };

    public static IReadOnlyList<SessionCardStat> Format(
        SessionOverview session, IReadOnlyList<SessionCardMetric> metrics, UnitSystem units) =>
        metrics.Select(metric => metric.Read(session, units)).ToList();
}
