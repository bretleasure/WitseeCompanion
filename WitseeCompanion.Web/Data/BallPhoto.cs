namespace WitseeCompanion.Web.Data;

public sealed class BallPhoto
{
    public required string UserId { get; init; }
    public string SourceId { get; init; } = "";
    public bool IsUserBall { get; init; }
    public long BallId { get; init; }
    public required byte[] Image { get; init; }
}
