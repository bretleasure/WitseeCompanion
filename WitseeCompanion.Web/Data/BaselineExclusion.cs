namespace WitseeCompanion.Web.Data;

public sealed class BaselineExclusion
{
    public required string UserId { get; init; }
    public string SourceId { get; init; } = "";
    public long SessionId { get; init; }
}
