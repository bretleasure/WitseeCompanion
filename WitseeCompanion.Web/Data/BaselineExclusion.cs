namespace WitseeCompanion.Web.Data;

public sealed class BaselineExclusion
{
    public required string UserId { get; init; }
    public long SessionId { get; init; }
}
