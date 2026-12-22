using WitseeCompanion.Models;

namespace WitseeCompanion.Web.Sessions;

public sealed record BaselinePoint(string Label, string AxisLabel, double? Value, long? SessionId = null)
{
    public string Formatted => ThrowColumn.Format(Value) ?? "Unavailable";
}

public sealed record BaselineSeries(string Key, string Label, double? Average, IReadOnlyList<BaselinePoint> Points)
{
    public string FormattedAverage => ThrowColumn.Format(Average) ?? "Unavailable";
}

public sealed record BaselineDashboard(
    IReadOnlyList<BaselineSeries> Series, int? IncludedSessionCount, bool Partial)
{
    private static readonly IReadOnlyList<ThrowColumn> Metrics = ThrowColumns.Available
        .Where(column => column.Measure is not null).ToList();
    private static readonly HashSet<string> FeaturedKeys =
        ["release-speed", "release-rpm", "axis-rotation", "axis-tilt"];

    public bool IsHome => IncludedSessionCount.HasValue;
    public string Heading => IsHome ? "Baseline" : "Session averages";
    public IEnumerable<BaselineSeries> Featured => Series.Where(series => FeaturedKeys.Contains(series.Key));

    public static BaselineDashboard ForHistory(
        IReadOnlyList<(SessionSummary Summary, IReadOnlyList<ThrowDto> Throws)> sessions, int included, bool partial)
    {
        return new(Metrics.Select(metric =>
        {
            var points = sessions.Select(session =>
            {
                var date = session.Summary.Date?.ToString("MMM d, yyyy");
                var axisLabel = session.Summary.Date?.ToString("MMM d") ?? $"Session {session.Summary.Id}";
                var label = date is null ? session.Summary.Name : $"{session.Summary.Name} · {date}";
                return new BaselinePoint(label, axisLabel, Mean(session.Throws.Select(metric.ReadMeasurement)), session.Summary.Id);
            }).ToList();
            return new BaselineSeries(metric.Key, metric.Heading, Mean(points.Select(point => point.Value)), points);
        }).ToList(), included, partial);
    }

    public static BaselineDashboard ForSession(SessionOverview session)
    {
        return new(Metrics.Select(metric =>
        {
            var points = session.Throws.Select(item =>
            {
                var label = item.ThrowNumber > 0 ? $"Throw #{item.ThrowNumber}" : $"Throw ID {item.Id}";
                var axisLabel = item.ThrowNumber > 0 ? $"#{item.ThrowNumber}" : item.Id.ToString();
                return new BaselinePoint(label, axisLabel, metric.ReadMeasurement(item));
            }).ToList();
            return new BaselineSeries(metric.Key, metric.Heading, Mean(points.Select(point => point.Value)), points);
        }).ToList(), null, session.Partial);
    }

    private static double? Mean(IEnumerable<double?> values)
    {
        var valid = values.OfType<double>().ToArray();
        if (valid.Length == 0)
        {
            return null;
        }

        var mean = valid.Sum(value => value / valid.Length);
        return double.IsFinite(mean) ? mean : null;
    }
}
