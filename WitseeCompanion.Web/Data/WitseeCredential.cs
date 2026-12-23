using WitseeCompanion.Web.Archive;

namespace WitseeCompanion.Web.Data;

public sealed class WitseeCredential
{
    public required string UserId { get; init; }
    public required string ProtectedToken { get; set; }
    public string? ArchiveSourceId { get; set; }
    public DateTime? SyncRequestedAtUtc { get; set; }
    public bool RecheckRequested { get; set; }
    public DateTime? LastSyncAttemptAtUtc { get; set; }
    public ArchiveImportResult? LastSyncResult { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
