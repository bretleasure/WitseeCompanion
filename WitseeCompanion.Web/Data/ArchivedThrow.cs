namespace WitseeCompanion.Web.Data;

public sealed class ArchivedThrow
{
    public required string UserId { get; init; }
    public required string SourceId { get; init; }
    public long SessionId { get; init; }
    public long ThrowId { get; init; }
    public required string SummaryJson { get; set; }
    public string? CalculationJson { get; set; }
    public string? VisualizationJson { get; set; }
    public int VisualizationSampleCount { get; set; }
    public bool CalculationIncomplete { get; set; } = true;
    public bool VisualizationIncomplete { get; set; } = true;
}
