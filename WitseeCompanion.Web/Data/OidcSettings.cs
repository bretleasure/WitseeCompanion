namespace WitseeCompanion.Web.Data;

public sealed class OidcSettings
{
    public const int SingletonId = 1;

    public int Id { get; init; } = SingletonId;
    public bool Enabled { get; set; }
    public bool DisablePasswordLogin { get; set; }
    public string? ProviderName { get; set; }
    public string? Issuer { get; set; }
    public string? ClientId { get; set; }
    public string? PublicBaseUrl { get; set; }
    public string? ProtectedSecret { get; set; }
    public string Revision { get; set; } = Guid.NewGuid().ToString("N");
}
