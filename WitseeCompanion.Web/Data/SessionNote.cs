namespace WitseeCompanion.Web.Data;

public sealed class SessionNote
{
    public required string UserId { get; init; }
    public required string SourceId { get; init; }
    public long SessionId { get; init; }
    public required string Text { get; set; }
    public DateTime ModifiedAtUtc { get; set; }
    public Guid Version { get; set; }
}
