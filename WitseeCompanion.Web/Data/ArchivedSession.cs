namespace WitseeCompanion.Web.Data;

public sealed class ArchivedSession
{
    public required string UserId { get; init; }
    public required string SourceId { get; init; }
    public long SessionId { get; init; }
    public required string DiscoveryJson { get; set; }
    public required string SessionJson { get; set; }
    public bool HasDetails { get; set; }
    public bool ThrowsComplete { get; set; }
    public List<ArchivedThrow> Throws { get; } = [];
}
