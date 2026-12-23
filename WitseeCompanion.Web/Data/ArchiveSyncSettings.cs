namespace WitseeCompanion.Web.Data;

public sealed class ArchiveSyncSettings
{
    public const int SingletonId = 1;

    public int Id { get; init; } = SingletonId;
    public int IntervalMinutes { get; set; }
}
