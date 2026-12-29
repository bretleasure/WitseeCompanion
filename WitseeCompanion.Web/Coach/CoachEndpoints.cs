using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Coach;

public sealed record CoachEndpoint(string Id, string Label, string Kind, Uri BaseUri,
    IReadOnlyList<string> Models, bool RequiresCredential, bool IsPersonal)
{
    internal bool IsGemini => Kind == CoachEndpoints.Gemini;

    // Bind the choice to the destination displayed when the form was rendered, including configured providers.
    public string SelectionValue(string model) => $"{Id}/{model}|{Kind}|{RequiresCredential}|{BaseUri.AbsoluteUri}";

    internal bool Matches(CoachConnection connection) =>
        Id == connection.EndpointId && Kind == connection.ProviderKind &&
        BaseUri.AbsoluteUri == connection.Destination;
}

public sealed class CoachEndpoints(IConfiguration configuration, CompanionDbContext database)
{
    internal const string Gemini = "Gemini";
    internal const string GeminiBase = "https://generativelanguage.googleapis.com/v1beta";
    private const string SavedPrefix = "ui:";
    private static readonly Regex ModelName = new(@"\A[A-Za-z0-9][A-Za-z0-9_./:-]{0,127}\z");
    private static readonly Regex GeminiModelName = new(@"\A[A-Za-z0-9][A-Za-z0-9_-]{0,127}\z");
    private static readonly Regex BasePath = new(@"\A/(?:[A-Za-z0-9_-]+/)*v1/?\z");

    public IReadOnlyList<CoachEndpoint> ReadConfigured() => configuration.GetSection("Coach:Endpoints").GetChildren()
        .Select(ReadEndpoint).OfType<CoachEndpoint>().ToArray();

    internal async Task<IReadOnlyList<CoachEndpoint>> ReadAsync(string userId, CancellationToken cancellationToken)
    {
        var definitions = await Accessible(userId).OrderBy(item => item.Label).ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);
        return [.. definitions.Select(FromDefinition).OfType<CoachEndpoint>(), .. ReadConfigured()];
    }

    internal async Task<CoachEndpoint?> FindAsync(string userId, string id, CancellationToken cancellationToken)
    {
        if (!id.StartsWith(SavedPrefix, StringComparison.Ordinal))
        {
            return ReadConfigured().FirstOrDefault(endpoint => endpoint.Id == id);
        }

        var definition = Guid.TryParseExact(id[SavedPrefix.Length..], "N", out var providerId)
            ? await Accessible(userId).SingleOrDefaultAsync(item => item.Id == providerId, cancellationToken)
            : null;
        return definition is null ? null : FromDefinition(definition);
    }

    internal async Task<CoachEndpoint?> ResolveAsync(CoachConnection connection, CancellationToken cancellationToken)
    {
        var endpoint = await FindAsync(connection.UserId, connection.EndpointId, cancellationToken);
        return endpoint is not null && endpoint.Matches(connection) &&
            endpoint.Models.Contains(connection.Model, StringComparer.Ordinal) ? endpoint : null;
    }

    internal static string SavedId(Guid id) => SavedPrefix + id.ToString("N");

    private IQueryable<CoachProviderDefinition> Accessible(string userId) =>
        database.CoachProviderDefinitions.AsNoTracking().Where(item => item.UserId == null || item.UserId == userId);

    private static CoachEndpoint? FromDefinition(CoachProviderDefinition definition) =>
        Create(SavedId(definition.Id), definition.Label, definition.Kind, definition.BaseUrl,
            definition.Models.Split('\n'), definition.AllowAnonymous, definition.UserId is not null);

    private static CoachEndpoint? ReadEndpoint(IConfigurationSection section)
    {
        var kind = section["Kind"] ?? "OpenAICompatible";
        var models = section.GetSection("Models").Get<string[]>() ?? (kind == "Hermes" ? ["hermes-agent"] : []);
        var label = section["Label"] ?? (kind == "Hermes" ? "Hermes Agent" : section.Key);
        return Create(section.Key, label, kind, section["BaseUrl"], models, section.GetValue<bool>("AllowAnonymous"), false);
    }

    internal static CoachEndpoint? Create(string id, string label, string kind, string? baseUrl,
        IReadOnlyList<string> models, bool allowAnonymous, bool personal)
    {
        if (kind is not ("OpenAICompatible" or "Hermes" or Gemini) || string.IsNullOrWhiteSpace(label) ||
            label.Length > 80 || !TryReadBaseUri(baseUrl, kind, personal, out var baseUri))
        {
            return null;
        }

        var pattern = kind == Gemini ? GeminiModelName : ModelName;
        return models.Count == 0 || models.Any(model => model is null || !pattern.IsMatch(model))
            ? null
            : new(id, label, kind, baseUri, models.Distinct(StringComparer.Ordinal).ToArray(),
                kind == Gemini || !allowAnonymous, personal);
    }

    internal static bool TryReadBaseUri(string? value, string kind, bool personal, out Uri baseUri)
    {
        baseUri = null!;
        if (value is null || value.Any(char.IsWhiteSpace) || value.IndexOfAny(['\\', '@', '?', '#', '%']) >= 0 ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.UserInfo.Length != 0 ||
            value.Contains("/./", StringComparison.Ordinal) || value.Contains("/../", StringComparison.Ordinal))
        {
            return false;
        }

        var isLoopbackHttp = uri.Scheme == Uri.UriSchemeHttp &&
            IPAddress.TryParse(uri.Host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);
        if (personal && (uri.Scheme != Uri.UriSchemeHttps || uri.IsLoopback ||
            (IPAddress.TryParse(uri.IdnHost.Trim('[', ']'), out var ip) && !CoachPublicNetwork.IsPublic(ip))))
        {
            return false;
        }

        if (kind == Gemini)
        {
            if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != "generativelanguage.googleapis.com" ||
                !uri.IsDefaultPort || uri.AbsolutePath.TrimEnd('/') != "/v1beta")
            {
                return false;
            }
        }
        else if ((uri.Scheme != Uri.UriSchemeHttps && !isLoopbackHttp) ||
            uri.HostNameType == UriHostNameType.Unknown || !BasePath.IsMatch(uri.AbsolutePath))
        {
            return false;
        }

        baseUri = new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
        return true;
    }
}
