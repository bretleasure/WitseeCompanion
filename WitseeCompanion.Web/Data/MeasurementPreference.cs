using WitseeCompanion.Web.Measurements;

namespace WitseeCompanion.Web.Data;

public sealed class MeasurementPreference
{
    public required string UserId { get; init; }
    public UnitSystem UnitSystem { get; set; }
}
