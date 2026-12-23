using Newtonsoft.Json;

namespace WitseeCompanion.Models;

public class VisualizationDto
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

    [JsonProperty("calculationsOutputId")]
    public long? CalculationsOutputId { get; set; }

    [JsonProperty("values")]
    public VisualizationData[] Values { get; set; } = [];

    [JsonProperty("throwNumber")]
    public int ThrowNumber { get; set; }

    [JsonProperty("sensorHole")]
    public SensorHole? SensorHole { get; set; }

    [JsonProperty("sensorName")]
    public string SensorName { get; set; } = string.Empty;

    [JsonProperty("userBallName")]
    public string? UserBallName { get; set; }

    [JsonProperty("createdAt")]
    public DateTimeOffset? CreatedAt { get; set; }
}

public class VisualizationData
{
    [JsonProperty("positionX", NullValueHandling = NullValueHandling.Ignore)]
    public double PositionX
    {
        get => ReportedPositionX.GetValueOrDefault();
        set => ReportedPositionX = value;
    }

    [JsonIgnore]
    public double? ReportedPositionX { get; private set; }

    public bool ShouldSerializePositionX() => ReportedPositionX.HasValue;

    [JsonProperty("positionY", NullValueHandling = NullValueHandling.Ignore)]
    public double PositionY
    {
        get => ReportedPositionY.GetValueOrDefault();
        set => ReportedPositionY = value;
    }

    [JsonIgnore]
    public double? ReportedPositionY { get; private set; }

    public bool ShouldSerializePositionY() => ReportedPositionY.HasValue;

    [JsonProperty("positionZ", NullValueHandling = NullValueHandling.Ignore)]
    public double PositionZ
    {
        get => ReportedPositionZ.GetValueOrDefault();
        set => ReportedPositionZ = value;
    }

    [JsonIgnore]
    public double? ReportedPositionZ { get; private set; }

    public bool ShouldSerializePositionZ() => ReportedPositionZ.HasValue;

    [JsonProperty("gyroLaneX")]
    public double GyroLaneX { get; set; }

    [JsonProperty("gyroLaneY")]
    public double GyroLaneY { get; set; }

    [JsonProperty("gyroLaneZ")]
    public double GyroLaneZ { get; set; }

    [JsonProperty("time")]
    public double Time { get; set; }

    [JsonProperty("quaternionX")]
    public double QuaternionX { get; set; }

    [JsonProperty("quaternionY")]
    public double QuaternionY { get; set; }

    [JsonProperty("quaternionZ")]
    public double QuaternionZ { get; set; }

    [JsonProperty("quaternionW")]
    public double QuaternionW { get; set; }
}
