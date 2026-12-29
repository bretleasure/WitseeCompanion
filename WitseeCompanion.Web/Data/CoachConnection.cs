namespace WitseeCompanion.Web.Data;

public sealed class CoachConnection
{
    public required string UserId { get; init; }
    public required string EndpointId { get; set; }
    public required string Destination { get; set; }
    public required string ProviderKind { get; set; }
    public required string Model { get; set; }
    public string? ProtectedCredential { get; set; }
    public bool Connected { get; set; }
    public Guid Version { get; set; }
}
