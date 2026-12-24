using WitseeCompanion.Models;
using WitseeCompanion.Web.Measurements;

namespace WitseeCompanion.Web.Sessions;

public sealed record ThrowColumn(
    string Key, string Label, MeasurementUnits? Units = null, Func<CalculationDto, double?>? Measure = null, string Group = "Release")
{
    public MeasurementUnit GetDisplayUnit(UnitSystem system) => Units?.For(system) ?? MeasurementUnit.Number;

    public string Heading(UnitSystem system) => GetDisplayUnit(system).Heading(Label);

    public string? DisplayValue(CalculationDto item, UnitSystem system)
    {
        if (Measure is null)
        {
            return !string.IsNullOrWhiteSpace(item.UserBallName)
                ? item.UserBallName
                : BallKey.FromThrow(item) is { } key ? $"Ball #{key.Id}" : null;
        }

        return GetDisplayUnit(system).Format(ReadMeasurement(item));
    }

    public double? ReadMeasurement(CalculationDto item) =>
        Measure?.Invoke(item) is { } value && double.IsFinite(value) ? value : null;
}

public static class ThrowColumns
{
    public static ThrowColumn Ball { get; } = new("ball", "Ball");

    public static IReadOnlyList<ThrowColumn> Available { get; } =
    [
        Ball,
        new("release-speed", "Release speed", MeasurementUnits.Speed, item => item.ReportedBallReleaseSpeedMs),
        new("release-rpm", "Release RPM", Measure: item => item.ReportedReleaseRpm),
        new("axis-rotation", "Axis rotation", MeasurementUnits.Degrees, item => item.ReportedAxisRotate),
        new("axis-tilt", "Axis tilt", MeasurementUnits.Degrees, item => item.ReportedAxisTilt),
        new("average-speed", "Average speed", MeasurementUnits.Speed, item => item.ReportedBallAverageSpeedMs, Group: "Ball motion"),
        new("loft", "Loft", MeasurementUnits.Distance, item => item.Loft, Group: "Ball motion"),
        new("release-angle", "Release angle", MeasurementUnits.Degrees, item => item.ReleaseAngle),
        new("total-bounce", "Total bounce", MeasurementUnits.Distance, item => item.TotalBounce, Group: "Ball motion"),
        new("swing-height", "Swing height", MeasurementUnits.Distance, item => item.SwingHeight, Group: "Approach and swing"),
        new("release-height", "Release height", MeasurementUnits.Distance, item => item.ReleaseHeight),
        new("skid-distance", "Skid distance", MeasurementUnits.Distance, item => item.SkidDistance, Group: "Ball motion"),
        new("hook-distance", "Hook distance", MeasurementUnits.Distance, item => item.HookDistance, Group: "Ball motion"),
        new("roll-distance", "Roll distance", MeasurementUnits.Distance, item => item.RollDistance, Group: "Ball motion"),
        new("skid-rev-change", "Skid rev change", Measure: item => item.SkidRevChange, Group: "Ball motion"),
        new("hook-rev-change", "Hook rev change", Measure: item => item.HookRevChange, Group: "Ball motion"),
        new("release-reversal", "Release reversal", Measure: item => item.ReleaseReversal),
        new("downswing-time", "Downswing time", MeasurementUnits.Seconds, item => item.DownSwingTime, Group: "Approach and swing"),
        new("approach-time", "Approach time", MeasurementUnits.Seconds, item => item.ApproachTime, Group: "Approach and swing"),
        new("pushaway-time", "Pushaway time", MeasurementUnits.Seconds, item => item.PushawayTime, Group: "Approach and swing"),
        new("backswing-time", "Backswing time", MeasurementUnits.Seconds, item => item.BackswingTime, Group: "Approach and swing"),
        new("pap-right", "PAP right", MeasurementUnits.Millimeters, item => item.PapRightMm, Group: "Positive axis point"),
        new("pap-down", "PAP down", MeasurementUnits.Millimeters, item => item.PapDownMm, Group: "Positive axis point"),
        new("pap-horizontal", "PAP horizontal", MeasurementUnits.Millimeters, item => item.PapHorizontalMm, Group: "Positive axis point"),
        new("pap-vertical", "PAP vertical", MeasurementUnits.Millimeters, item => item.PapVerticalMm, Group: "Positive axis point"),
        new("end-bounce", "End bounce", Measure: item => item.EndBounce, Group: "Ball motion"),
        new("approach-length", "Approach length", MeasurementUnits.Distance, item => item.ReportedApproachLength, Group: "Approach and swing")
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
