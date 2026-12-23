using Newtonsoft.Json;

namespace WitseeCompanion.Models;

public class SessionDto
{
    private BowlingSessionType? _type;
    private int? _oilPatternLength;
    private double? _approachLength;
    private int? _throwsCount;

    [JsonProperty("id")]
    public long Id { get; set; }

    [JsonProperty("name")]
    public string Name { get; set; } = string.Empty;

    [JsonProperty("type", NullValueHandling = NullValueHandling.Ignore)]
    public BowlingSessionType Type
    {
        get => _type.GetValueOrDefault();
        set => _type = value;
    }

    public bool ShouldSerializeType() => _type.HasValue;

    [JsonProperty("oilPatternPresetId")]
    public Guid? OilPatternPresetId { get; set; }

    [JsonProperty("oilPatternLength", NullValueHandling = NullValueHandling.Ignore)]
    public int OilPatternLength
    {
        get => _oilPatternLength.GetValueOrDefault();
        set => _oilPatternLength = value;
    }

    public bool ShouldSerializeOilPatternLength() => _oilPatternLength.HasValue;

    [JsonProperty("approachLength", NullValueHandling = NullValueHandling.Ignore)]
    public double ApproachLength
    {
        get => _approachLength.GetValueOrDefault();
        set => _approachLength = value;
    }

    public bool ShouldSerializeApproachLength() => _approachLength.HasValue;

    [JsonProperty("createdAt")]
    public DateTimeOffset? CreatedAt { get; set; }

    [JsonProperty("endedAt")]
    public DateTimeOffset? EndedAt { get; set; }

    [JsonProperty("feedback")]
    public string? Feedback { get; set; }

    [JsonProperty("throwsCount", NullValueHandling = NullValueHandling.Ignore)]
    public int ThrowsCount
    {
        get => _throwsCount.GetValueOrDefault();
        set => _throwsCount = value;
    }

    public bool ShouldSerializeThrowsCount() => _throwsCount.HasValue;

    [JsonProperty("sensorsIds")]
    public long[] SensorsIds { get; set; } = [];

    public bool ShouldSerializeSensorsIds() => SensorsIds is { Length: > 0 };

    [JsonProperty("userBallsIds")]
    public long[] UserBallsIds { get; set; } = [];

    public bool ShouldSerializeUserBallsIds() => UserBallsIds is { Length: > 0 };

    [JsonProperty("ballsIds")]
    public long[] BallsIds { get; set; } = [];

    public bool ShouldSerializeBallsIds() => BallsIds is { Length: > 0 };
}