using WitseeCompanion.Models;
using WitseeCompanion.Web.Measurements;

namespace WitseeCompanion.Web.Sessions;

public sealed record TrajectoryPoint(double DownLane, double Lateral, double Height);

public sealed record ThrowTrajectory(
    IReadOnlyList<TrajectoryPoint> Points, MeasurementUnit Unit, int? SwingPeak, int? Release,
    int? FirstContact, int? RollStart)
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
        var releaseSource = calculation?.ReleasePoint ?? details.Summary.ReleasePoint;
        var releasePoint = At(values, releaseSource);
        var swingSource = calculation?.SwingStartPoint ?? details.Summary.SwingStartPoint;
        var start = swingSource < releaseSource && At(values, swingSource).HasValue
            ? swingSource.GetValueOrDefault()
            : 0;

        var samples = new List<(int Index, Position Position)>();
        for (var index = start; index < values.Length; index++)
        {
            if (ReadPoint(values[index]) is { } position)
            {
                samples.Add((index, position));
            }
        }

        if (samples.Count < 2 || samples.All(sample => sample.Position == samples[0].Position))
        {
            return null;
        }

        var origin = releasePoint ?? samples[0].Position;
        var landingSource = calculation?.FirstTouchDown ?? details.Summary.FirstTouchDown;
        var contact = landingSource > (releaseSource ?? start) ? At(values, landingSource) : null;
        var level = contact?.Y ?? origin.Y;
        var loft = calculation?.Loft ?? details.Summary.Loft;
        var scale = releasePoint.HasValue && contact is { } touch
            ? FindDistanceScale(double.Hypot(touch.X - origin.X, touch.Z - origin.Z), loft)
            : null;
        var unit = scale.HasValue ? MeasurementUnits.Distance.For(system) : MeasurementUnit.Number;
        var factor = (scale ?? 1) * unit.Scale;
        var sourceIndices = new Dictionary<int, int>();
        var points = new List<TrajectoryPoint>();
        foreach (var sample in samples)
        {
            // Relative to a bowler looking toward the pins: X is lateral, Y is vertical and Z is down the lane.
            var point = new TrajectoryPoint(
                (sample.Position.Z - origin.Z) * factor,
                (sample.Position.X - origin.X) * factor,
                (sample.Position.Y - level) * factor);
            if (double.IsFinite(point.DownLane) && double.IsFinite(point.Lateral) && double.IsFinite(point.Height))
            {
                sourceIndices.Add(sample.Index, points.Count);
                points.Add(point);
            }
        }

        if (points.Count < 2)
        {
            return null;
        }

        var release = FindIndex(sourceIndices, releaseSource);
        var landing = contact.HasValue ? FindIndex(sourceIndices, landingSource) : null;
        var secondContact = FindIndex(sourceIndices, calculation?.SecondTouchDown ?? details.Summary.SecondTouchDown);
        var swingPeak = release is { } releaseIndex && releaseIndex > 0
            ? Enumerable.Range(0, releaseIndex).MaxBy(index => points[index].Height)
            : (int?)null;
        var totalBounce = calculation?.TotalBounce ?? details.Summary.TotalBounce;
        var rollStart = FindRollStart(points, release, landing, secondContact, totalBounce, unit);
        if (rollStart is { } roll)
        {
            for (var index = roll; index < points.Count; index++)
            {
                points[index] = points[index] with { Height = 0 };
            }
        }

        return new ThrowTrajectory(points, unit, swingPeak, release, landing, rollStart);
    }

    private static int? FindRollStart(
        List<TrajectoryPoint> points, int? release, int? landing, int? secondContact, double? totalBounce, MeasurementUnit unit)
    {
        if (landing is not { } contact)
        {
            return null;
        }

        var start = Math.Max(contact, secondContact ?? contact);
        if (unit.Symbol is not null && totalBounce > 0 && unit.Convert(totalBounce) is { } bounceDistance &&
            bounceDistance >= double.Hypot(points[contact].DownLane, points[contact].Lateral))
        {
            // Total bounce ends where Witsee reports sustained contact with the lane.
            for (var index = start; index < points.Count - 1; index++)
            {
                var point = points[index];
                if (double.Hypot(point.DownLane, point.Lateral) >= bounceDistance)
                {
                    return index;
                }
            }

            return null;
        }

        // Remove small height variations only once the rest of the recording stays close to lane level.
        var tolerance = unit.Symbol is not null ? 0.002 * unit.Scale : Math.Abs(points[release ?? 0].Height) * 0.01;
        var settled = points.Count;
        while (settled > start && Math.Abs(points[settled - 1].Height) <= tolerance)
        {
            settled--;
        }

        return points.Count - settled >= 2 ? settled : null;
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

    private static int? FindIndex(IReadOnlyDictionary<int, int> indices, int? index) =>
        index is { } source && indices.TryGetValue(source, out var displayed) ? displayed : null;

    private static Position? At(VisualizationData[] samples, int? index) =>
        index is { } point && point >= 0 && point < samples.Length ? ReadPoint(samples[point]) : null;

    private static Position? ReadPoint(VisualizationData? sample) =>
        sample?.ReportedPositionX is { } x && sample.ReportedPositionY is { } y && sample.ReportedPositionZ is { } z &&
        double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z)
            ? new Position(x, y, z)
            : null;

    private readonly record struct Position(double X, double Y, double Z);
}
