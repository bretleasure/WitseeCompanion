namespace WitseeCompanion.Web.Data;

public sealed class CoachReview
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string UserId { get; init; }
    public required string SourceId { get; init; }
    public long SessionId { get; init; }
    public required string Markdown { get; set; }
    public string Origin { get; set; } = "Pasted";
    public string? Provider { get; set; }
    public string? Model { get; set; }
    public int? PromptVersion { get; set; }
    public int? SchemaVersion { get; set; }
    public string? InputRevision { get; set; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime ModifiedAtUtc { get; set; }
    public Guid Version { get; set; }
}
