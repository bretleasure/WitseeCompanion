namespace WitseeCompanion.Web.Data;

public sealed class BallColorPreference
{
    public required string UserId { get; init; }
    public required string SourceId { get; init; }
    public bool IsUserBall { get; init; }
    public long BallId { get; init; }
    public required string Color { get; init; }
}
