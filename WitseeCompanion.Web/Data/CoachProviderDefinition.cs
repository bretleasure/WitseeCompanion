namespace WitseeCompanion.Web.Data;

public sealed class CoachProviderDefinition
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string? UserId { get; init; }
    public required string Label { get; set; }
    public required string Kind { get; set; }
    public required string BaseUrl { get; set; }
    public required string Models { get; set; }
    public bool AllowAnonymous { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}
