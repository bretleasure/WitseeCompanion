using WitseeCompanion.Models;
using WitseeCompanion.Web.Measurements;

namespace WitseeCompanion.Web.Sessions;

public sealed record ThrowColumn(
    string Key, string Label, MeasurementUnits? Units = null, Func<ThrowDto, double?>? Measure = null)
{
    public MeasurementUnit GetDisplayUnit(UnitSystem system) => Units?.For(system) ?? MeasurementUnit.Number;

    public string Heading(UnitSystem system) => GetDisplayUnit(system).Heading(Label);

    public string? DisplayValue(ThrowDto item, UnitSystem system)
    {
        if (Measure is null)
        {
            return !string.IsNullOrWhiteSpace(item.UserBallName)
                ? item.UserBallName
                : BallKey.FromThrow(item) is { } key ? $"Ball #{key.Id}" : null;
        }

        return GetDisplayUnit(system).Format(ReadMeasurement(item));
    }

    public double? ReadMeasurement(ThrowDto item) =>
        Measure?.Invoke(item) is { } value && double.IsFinite(value) ? value : null;
}

public static class ThrowColumns
{
    public static IReadOnlyList<ThrowColumn> Available { get; } =
    [
        new("ball", "Ball"),
        new("release-speed", "Release speed", MeasurementUnits.Speed, item => item.ReportedBallReleaseSpeedMs),
        new("release-rpm", "Release RPM", Measure: item => item.ReportedReleaseRpm),
        new("axis-rotation", "Axis rotation", MeasurementUnits.Degrees, item => item.ReportedAxisRotate),
        new("axis-tilt", "Axis tilt", MeasurementUnits.Degrees, item => item.ReportedAxisTilt),
        new("average-speed", "Average speed", MeasurementUnits.Speed, item => item.ReportedBallAverageSpeedMs),
        new("loft", "Loft", MeasurementUnits.Distance, item => item.Loft),
        new("release-angle", "Release angle", MeasurementUnits.Degrees, item => item.ReleaseAngle),
        new("total-bounce", "Total bounce", MeasurementUnits.Distance, item => item.TotalBounce),
        new("swing-height", "Swing height", Measure: item => item.SwingHeight),
        new("release-height", "Release height", Measure: item => item.ReleaseHeight),
        new("skid-distance", "Skid distance", Measure: item => item.SkidDistance),
        new("hook-distance", "Hook distance", Measure: item => item.HookDistance),
        new("roll-distance", "Roll distance", Measure: item => item.RollDistance),
        new("skid-rev-change", "Skid rev change", Measure: item => item.SkidRevChange),
        new("hook-rev-change", "Hook rev change", Measure: item => item.HookRevChange),
        new("release-reversal", "Release reversal", Measure: item => item.ReleaseReversal),
        new("downswing-time", "Downswing time", Measure: item => item.DownSwingTime),
        new("approach-time", "Approach time", Measure: item => item.ApproachTime),
        new("pushaway-time", "Pushaway time", Measure: item => item.PushawayTime),
        new("backswing-time", "Backswing time", Measure: item => item.BackswingTime),
        new("pap-right", "PAP right", MeasurementUnits.Millimeters, item => item.PapRightMm),
        new("pap-down", "PAP down", MeasurementUnits.Millimeters, item => item.PapDownMm),
        new("pap-horizontal", "PAP horizontal", MeasurementUnits.Millimeters, item => item.PapHorizontalMm),
        new("pap-vertical", "PAP vertical", MeasurementUnits.Millimeters, item => item.PapVerticalMm),
        new("end-bounce", "End bounce", Measure: item => item.EndBounce),
        new("approach-length", "Approach length", Measure: item => item.ReportedApproachLength)
    ];

    private static readonly IReadOnlyDictionary<string, ThrowColumn> ByKey =
        Available.ToDictionary(column => column.Key, StringComparer.Ordinal);

    public static IReadOnlyList<ThrowColumn> Defaults { get; } =
        Select(["ball", "release-speed", "release-rpm", "axis-rotation", "axis-tilt"]);

    public static IReadOnlyList<ThrowColumn> Select(IEnumerable<string> keys)
    {
        var columns = new List<ThrowColumn>();
        foreach (var key in keys.Distinct(StringComparer.Ordinal))
        {
            if (!string.IsNullOrEmpty(key) && ByKey.TryGetValue(key, out var column))
            {
                columns.Add(column);
            }
        }

        return columns;
    }
}
