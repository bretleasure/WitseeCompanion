namespace WitseeCompanion.Web.Data;

public sealed class ArchiveSource
{
    public required string UserId { get; init; }
    public required string Id { get; init; }
    public DateTime? LastImportAtUtc { get; set; }
    public DateTime? LastSuccessfulImportAtUtc { get; set; }
    public bool LastImportIncomplete { get; set; }
}
