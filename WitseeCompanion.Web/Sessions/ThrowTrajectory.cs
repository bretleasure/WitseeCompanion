using WitseeCompanion.Models;
using WitseeCompanion.Web.Measurements;

namespace WitseeCompanion.Web.Sessions;

public sealed record TrajectoryPoint(double DownLane, double Lateral, double Height);

public sealed record ThrowTrajectory(
    IReadOnlyList<TrajectoryPoint> Points, MeasurementUnit Unit, bool StartsAtRelease, bool HasLaneReference)
{
    public string? FormatDistance(double displayedValue) => Unit.Format(displayedValue / Unit.Scale);

    public static ThrowTrajectory? Create(ThrowOverview details, UnitSystem system)
    {
        var values = details.Visualization?.Values;
        if (values is null || values.Length < 2)
        {
            return null;
        }

        var calculation = details.Calculation;
        var release = calculation?.ReleasePoint ?? details.Summary.ReleasePoint;
        var releasePoint = At(values, release);
        var start = releasePoint.HasValue ? release.GetValueOrDefault() : 0;
        var impact = calculation?.ImpactPoint ?? details.Summary.ImpactPoint;
        var end = impact is { } index && index > start && index < values.Length ? index : values.Length - 1;
        var samples = values[start..(end + 1)].Select(ReadPoint).OfType<Position>().ToArray();
        if (samples.Length < 2 || samples.All(point => point == samples[0]))
        {
            return null;
        }

        var origin = samples[0];
        var landing = calculation?.FirstTouchDown ?? details.Summary.FirstTouchDown;
        var contact = landing > start && landing <= end ? At(values, landing) : null;
        var level = contact?.Y ?? origin.Y;
        var loft = calculation?.Loft ?? details.Summary.Loft;
        var scale = releasePoint.HasValue && contact is { } touch
            ? FindDistanceScale(double.Hypot(touch.X - origin.X, touch.Z - origin.Z), loft)
            : null;
        var unit = scale.HasValue ? MeasurementUnits.Distance.For(system) : MeasurementUnit.Number;
        var factor = (scale ?? 1) * unit.Scale;

        // Relative to a bowler looking at the pins: X is lateral, Y is vertical and Z is down the lane.
        var points = samples.Select(point => new TrajectoryPoint(
            (point.Z - origin.Z) * factor,
            (point.X - origin.X) * factor,
            (point.Y - level) * factor))
            .Where(point => double.IsFinite(point.DownLane) && double.IsFinite(point.Lateral) && double.IsFinite(point.Height))
            .ToArray();

        return points.Length >= 2 ? new ThrowTrajectory(points, unit, releasePoint.HasValue, contact.HasValue) : null;
    }

    private static double? FindDistanceScale(double distance, double? loft)
    {
        if (distance <= 0 || !double.IsFinite(distance) || loft is not { } length || length <= 0 || !double.IsFinite(length))
        {
            return null;
        }

        // Use physical units only when the sampled release-to-contact distance agrees with Witsee's loft measurement.
        double[] metersPerUnit = [1, 0.01, 0.001];
        foreach (var scale in metersPerUnit)
        {
            if (Math.Abs(distance * scale - length) <= length * 0.15)
            {
                return scale;
            }
        }

        return null;
    }

    private static Position? At(VisualizationData[] samples, int? index) =>
        index is { } point && point >= 0 && point < samples.Length ? ReadPoint(samples[point]) : null;

    private static Position? ReadPoint(VisualizationData? sample) =>
        sample?.ReportedPositionX is { } x && sample.ReportedPositionY is { } y && sample.ReportedPositionZ is { } z &&
        double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z)
            ? new Position(x, y, z)
            : null;

    private readonly record struct Position(double X, double Y, double Z);
}
