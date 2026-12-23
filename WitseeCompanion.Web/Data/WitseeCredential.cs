namespace WitseeCompanion.Web.Data;

public sealed class WitseeCredential
{
    public required string UserId { get; init; }
    public required string ProtectedToken { get; set; }
    public string? ArchiveSourceId { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
