using WitseeCompanion.Web.Measurements;

namespace WitseeCompanion.Web.Coach;

internal static class CoachStatistics
{
    public static MetricMean Mean(double?[] readings) =>
        new(readings.Count(value => value.HasValue), MeasurementAverage.Calculate(readings));

    public static MetricStats Describe(double?[] readings)
    {
        var mean = Mean(readings);
        if (mean.N == 0)
        {
            return new(0, null, null, null, null);
        }

        var valid = readings.OfType<double>().ToArray();
        var minimum = valid.Min();
        var maximum = valid.Max();
        double? deviation = null;
        if (valid.Length > 1 && mean.Mean is { } average)
        {
            // Scaling keeps the squared deviations within range even for very large readings.
            var scale = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
            deviation = scale == 0 ? 0 :
                scale * Math.Sqrt(valid.Average(value => Math.Pow(value / scale - average / scale, 2)));
        }

        return new(mean.N, Round(mean.Mean), Round(minimum), Round(maximum), Round(deviation));
    }

    public static Comparison Compare(double? current, double?[] sessionMeans)
    {
        var reference = Mean(sessionMeans);
        return new(reference.N, Round(reference.Mean), Round(current - reference.Mean));
    }

    public static double? Round(double? value) =>
        value is { } number && double.IsFinite(number) ? Math.Round(number, 2) : null;
}
