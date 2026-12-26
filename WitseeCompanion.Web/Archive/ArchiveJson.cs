using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WitseeCompanion.Web.Archive;

internal static class ArchiveJson
{
    private static readonly JsonSerializerSettings Settings = new() { NullValueHandling = NullValueHandling.Ignore };

    public static string Write<T>(T value) => JsonConvert.SerializeObject(value, Settings);

    public static T Read<T>(string json) where T : class =>
        JsonConvert.DeserializeObject<T>(json) ?? throw new InvalidDataException("An archived Witsee record is invalid.");

    public static string Merge<T>(string savedJson, T incoming) => MergePayloads(savedJson, Write(incoming));

    private static JObject ParsePayload(string json)
    {
        // Keep offsets intact even when the server and the bowler are in different time zones.
        using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
        return JObject.Load(reader);
    }

    public static string MergePayloads(string savedJson, string incomingJson)
    {
        var saved = ParsePayload(savedJson);
        var update = ParsePayload(incomingJson);
        // Empty DTO strings and omitted fields can come from a less detailed upstream response.
        foreach (var property in update.Properties().Where(property => property.Value.Type == JTokenType.String &&
            property.Value.Value<string>() is "").ToArray())
        {
            if (saved[property.Name] is not null)
            {
                property.Remove();
            }
        }

        saved.Merge(update, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
        return saved.ToString(Formatting.None);
    }
}
