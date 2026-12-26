namespace WitseeCompanion.Web.Measurements;

internal static class MeasurementAverage
{
    public static double? Calculate(IEnumerable<double?> values)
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
