using Newtonsoft.Json;

namespace WitseeCompanion.Models;

public class CalculationDto
{
    [JsonProperty("id")]
    public long Id { get; set; }

    [JsonProperty("userId")]
    public Guid UserId { get; set; }

    [JsonProperty("bowlingSessionId")]
    public long BowlingSessionId { get; set; }

    [JsonProperty("sensorId")]
    public long? SensorId { get; set; }

    [JsonProperty("userBallId")]
    public long? UserBallId { get; set; }

    [JsonProperty("ballId")]
    public long? BallId { get; set; }

    [JsonProperty("throwNumber")]
    public int ThrowNumber { get; set; }

    public bool ShouldSerializeUserId() => UserId != Guid.Empty;
    public bool ShouldSerializeBowlingSessionId() => BowlingSessionId > 0;
    public bool ShouldSerializeThrowNumber() => ThrowNumber > 0;

    [JsonProperty("releaseRpm", NullValueHandling = NullValueHandling.Ignore)]
    public double ReleaseRpm
    {
        get => ReportedReleaseRpm.GetValueOrDefault();
        set => ReportedReleaseRpm = value;
    }

    [JsonIgnore]
    public double? ReportedReleaseRpm { get; private set; }

    public bool ShouldSerializeReleaseRpm() => ReportedReleaseRpm.HasValue;

    [JsonProperty("ballReleaseSpeedMs", NullValueHandling = NullValueHandling.Ignore)]
    public double BallReleaseSpeedMs
    {
        get => ReportedBallReleaseSpeedMs.GetValueOrDefault();
        set => ReportedBallReleaseSpeedMs = value;
    }

    [JsonIgnore]
    public double? ReportedBallReleaseSpeedMs { get; private set; }

    public bool ShouldSerializeBallReleaseSpeedMs() => ReportedBallReleaseSpeedMs.HasValue;

    [JsonProperty("ballAverageSpeedMs", NullValueHandling = NullValueHandling.Ignore)]
    public double BallAverageSpeedMs
    {
        get => ReportedBallAverageSpeedMs.GetValueOrDefault();
        set => ReportedBallAverageSpeedMs = value;
    }

    [JsonIgnore]
    public double? ReportedBallAverageSpeedMs { get; private set; }

    public bool ShouldSerializeBallAverageSpeedMs() => ReportedBallAverageSpeedMs.HasValue;

    [JsonProperty("axisRotate", NullValueHandling = NullValueHandling.Ignore)]
    public double AxisRotate
    {
        get => ReportedAxisRotate.GetValueOrDefault();
        set => ReportedAxisRotate = value;
    }

    [JsonIgnore]
    public double? ReportedAxisRotate { get; private set; }

    public bool ShouldSerializeAxisRotate() => ReportedAxisRotate.HasValue;

    [JsonProperty("axisTilt", NullValueHandling = NullValueHandling.Ignore)]
    public double AxisTilt
    {
        get => ReportedAxisTilt.GetValueOrDefault();
        set => ReportedAxisTilt = value;
    }

    [JsonIgnore]
    public double? ReportedAxisTilt { get; private set; }

    public bool ShouldSerializeAxisTilt() => ReportedAxisTilt.HasValue;

    [JsonProperty("loft")]
    public double? Loft { get; set; }

    [JsonProperty("releaseAngle")]
    public double? ReleaseAngle { get; set; }

    [JsonProperty("totalBounce")]
    public double? TotalBounce { get; set; }

    [JsonProperty("swingHeight")]
    public double? SwingHeight { get; set; }

    [JsonProperty("releaseHeight")]
    public double? ReleaseHeight { get; set; }

    [JsonProperty("skidDistance")]
    public double? SkidDistance { get; set; }

    [JsonProperty("hookDistance")]
    public double? HookDistance { get; set; }

    [JsonProperty("rollDistance")]
    public double? RollDistance { get; set; }

    [JsonProperty("skidRevChange")]
    public double? SkidRevChange { get; set; }

    [JsonProperty("hookRevChange")]
    public double? HookRevChange { get; set; }

    [JsonProperty("releaseReversal")]
    public double? ReleaseReversal { get; set; }

    [JsonProperty("downSwingTime")]
    public double? DownSwingTime { get; set; }

    [JsonProperty("approachTime")]
    public double? ApproachTime { get; set; }

    [JsonProperty("pushawayTime")]
    public double? PushawayTime { get; set; }

    [JsonProperty("backswingTime")]
    public double? BackswingTime { get; set; }

    [JsonProperty("papRightMm")]
    public double? PapRightMm { get; set; }

    [JsonProperty("papDownMm")]
    public double? PapDownMm { get; set; }

    [JsonProperty("papHorizontalMm")]
    public double? PapHorizontalMm { get; set; }

    [JsonProperty("papVerticalMm")]
    public double? PapVerticalMm { get; set; }

    [JsonProperty("endBounce")]
    public int? EndBounce { get; set; }

    [JsonProperty("releasePoint")]
    public int? ReleasePoint { get; set; }

    [JsonProperty("impactPoint")]
    public int? ImpactPoint { get; set; }

    [JsonProperty("firstTouchDown")]
    public int? FirstTouchDown { get; set; }

    [JsonProperty("secondTouchDown")]
    public int? SecondTouchDown { get; set; }

    [JsonProperty("swingStartPoint")]
    public int? SwingStartPoint { get; set; }

    [JsonProperty("hookStartPoint")]
    public int? HookStartPoint { get; set; }

    [JsonProperty("hookEndPoint")]
    public int? HookEndPoint { get; set; }

    [JsonProperty("sensorHole")]
    public SensorHole? SensorHole { get; set; }

    [JsonProperty("sensorName")]
    public string SensorName { get; set; } = string.Empty;

    [JsonProperty("userBallName")]
    public string? UserBallName { get; set; }

    [JsonProperty("approachLength", NullValueHandling = NullValueHandling.Ignore)]
    public double ApproachLength
    {
        get => ReportedApproachLength.GetValueOrDefault();
        set => ReportedApproachLength = value;
    }

    [JsonIgnore]
    public double? ReportedApproachLength { get; private set; }

    public bool ShouldSerializeApproachLength() => ReportedApproachLength.HasValue;

    [JsonProperty("createdAt")]
    public DateTimeOffset? CreatedAt { get; set; }

    [JsonProperty("throwMadeAt")]
    public DateTimeOffset? ThrowMadeAt { get; set; }
}
