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

        const int partsPerInch = 16;
        const int partsPerFoot = 12 * partsPerInch;
        var totalParts = Math.Round(Math.Abs(value) * partsPerFoot, MidpointRounding.AwayFromZero);
        if (!double.IsFinite(totalParts))
        {
            return null;
        }

        var feet = Math.Floor(totalParts / partsPerFoot);
        var parts = (int)(totalParts % partsPerFoot);
        var inches = parts / partsPerInch;
        var numerator = parts % partsPerInch;
        var denominator = partsPerInch;

        while (numerator > 0 && numerator % 2 == 0)
        {
            numerator /= 2;
            denominator /= 2;
        }

        var inchText = inches.ToString();
        if (numerator > 0)
        {
            var fraction = $"{numerator}/{denominator}";
            inchText = inches > 0 ? $"{inches}-{fraction}" : fraction;
        }

        var feetText = feet > 0 ? $"{feet:0}' " : "";
        var sign = value < 0 && totalParts > 0 ? "-" : "";
        return $"{sign}{feetText}{inchText}\"";
    }

    public string Heading(string label) =>
        ValueSymbol is { } symbol ? $"{label} ({symbol})" : label;
}

public sealed record MeasurementUnits(MeasurementUnit Metric, MeasurementUnit Imperial)
{
    public static MeasurementUnits Speed { get; } = new(new("km/h", 3.6), new("mph", 1 / 0.44704));
    public static MeasurementUnits Distance { get; } = new(new("m"), new("ft", 1 / 0.3048, UseFeetAndInches: true));
    public static MeasurementUnits Millimeters { get; } = new(new("mm"), new("ft", 1 / 304.8, UseFeetAndInches: true));
    public static MeasurementUnits Seconds { get; } = new(new("s"), new("s"));
    public static MeasurementUnits Degrees { get; } = new(new("°"), new("°"));

    public MeasurementUnit For(UnitSystem system) => system == UnitSystem.Metric ? Metric : Imperial;
}
