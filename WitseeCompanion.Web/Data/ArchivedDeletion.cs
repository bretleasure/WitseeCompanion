namespace WitseeCompanion.Web.Data;

public sealed class ArchivedDeletion
{
    public required string UserId { get; init; }
    public required string SourceId { get; init; }
    public long SessionId { get; init; }

    // Witsee throw IDs are positive. Zero represents deletion of the whole session.
    public long ThrowId { get; init; }
}
