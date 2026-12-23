namespace WitseeCompanion.Web.Measurements;

public sealed record MeasurementUnit(string? Symbol = null, double Scale = 1, bool UseFeetAndInches = false)
{
    public static MeasurementUnit Number { get; } = new();

    public string? ValueSymbol => UseFeetAndInches ? "ft/in" : Symbol;

    public double? Convert(double? sourceValue) =>
        sourceValue * Scale is { } value && double.IsFinite(value) ? value : null;

    public string? Format(double? sourceValue)
    {
        if (Convert(sourceValue) is not { } value)
        {
            return null;
        }

        if (!UseFeetAndInches)
        {
            return value.ToString("0.##");
        }

        var totalInches = Math.Round(Math.Abs(value) * 12, 2);
        var feet = Math.Floor(totalInches / 12);
        var inches = totalInches % 12;
        var sign = value < 0 && totalInches > 0 ? "-" : "";
        return $"{sign}{feet:0} ft {inches:0.##} in";
    }

    public string Heading(string label) =>
        ValueSymbol is { } symbol ? $"{label} ({symbol})" : label;
}

public sealed record MeasurementUnits(MeasurementUnit Metric, MeasurementUnit Imperial)
{
    public static MeasurementUnits Speed { get; } = new(new("km/h", 3.6), new("mph", 1 / 0.44704));
    public static MeasurementUnits Distance { get; } = new(new("m"), new("ft", 1 / 0.3048, UseFeetAndInches: true));
    public static MeasurementUnits Millimeters { get; } = new(new("mm"), new("in", 1 / 25.4));
    public static MeasurementUnits Degrees { get; } = new(new("°"), new("°"));

    public MeasurementUnit For(UnitSystem system) => system == UnitSystem.Metric ? Metric : Imperial;
}
