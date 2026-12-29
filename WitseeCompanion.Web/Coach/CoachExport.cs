using System.Text.Json.Serialization;

namespace WitseeCompanion.Web.Coach;

internal sealed record CoachExport(
    int SchemaVersion, Dictionary<string, MetricDefinition> Metrics, ExportScope Scope, CurrentSession Current,
    ExportProfile? Profile, HistorySession[]? History, Dictionary<string, Comparison>? Recent,
    ExportBaseline? Baseline, DatedFeedback[]? PreviousFeedback);

internal sealed record MetricDefinition(string Label, string Unit);
internal sealed record ExportScope(int PreviousSessionsRequested, int PreviousSessionsIncluded, bool SummariesOnly);
internal sealed record ExportProfile(string? Handedness, string? DeliveryStyle, string? Experience, string? Goals);

internal sealed record CurrentSession(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] DateTimeOffset? Date, bool Partial, int ThrowCount,
    ThrowReading[]? Throws, Dictionary<string, MetricStats> Stats,
    Dictionary<string, MetricMean>? FirstThird, Dictionary<string, MetricMean>? LastThird,
    Dictionary<string, BallSummary>? Balls, string? Notes);

internal sealed record ThrowReading(int Number)
{
    [JsonExtensionData]
    public Dictionary<string, object?> Readings { get; } = [];
}

internal sealed record MetricStats(int N,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? Mean,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? Min,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? Max, double? Sd);

internal sealed record MetricMean(int N, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? Mean);
internal sealed record BallSummary(string? Name, int ThrowCount, Dictionary<string, MetricStats> Stats);
internal sealed record HistorySession(DateTimeOffset Date, bool Partial, int ThrowCount,
    Dictionary<string, MetricMean> Stats, string? Notes);
internal sealed record Comparison(int Sessions, double? Mean, double? Delta);
internal sealed record ExportBaseline(int SessionCount, bool Partial, Dictionary<string, Comparison> Stats);
internal sealed record DatedFeedback(DateTimeOffset SessionDate, string Markdown);
