using Newtonsoft.Json;

namespace WitseeCompanion.Models;

public class SessionDto
{
    [JsonProperty("id")]
    public long Id { get; set; }

    [JsonProperty("name")]
    public string Name { get; set; } = string.Empty;

    [JsonProperty("type")]
    public BowlingSessionType Type { get; set; }

    [JsonProperty("oilPatternPresetId")]
    public Guid? OilPatternPresetId { get; set; }

    [JsonProperty("oilPatternLength")]
    public int OilPatternLength { get; set; }

    [JsonProperty("approachLength")]
    public double ApproachLength { get; set; }

    [JsonProperty("createdAt")]
    public DateTimeOffset? CreatedAt { get; set; }

    [JsonProperty("endedAt")]
    public DateTimeOffset? EndedAt { get; set; }

    [JsonProperty("feedback")]
    public string? Feedback { get; set; }

    [JsonProperty("throwsCount")]
    public int ThrowsCount { get; set; }

    [JsonProperty("sensorsIds")]
    public long[] SensorsIds { get; set; } = [];

    [JsonProperty("userBallsIds")]
    public long[] UserBallsIds { get; set; } = [];

    [JsonProperty("ballsIds")]
    public long[] BallsIds { get; set; } = [];
}