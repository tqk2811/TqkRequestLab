using System.Text.Json.Nodes;
using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace TqkRequestLab.Importers.Helpers;

/// <summary>Đổi YAML sang <see cref="JsonNode"/> (và ngược lại) để dùng chung code đọc với các định dạng JSON.</summary>
public static class YamlJsonConverter
{
    private static readonly IDeserializer _deserializer = new DeserializerBuilder().Build();

    private static readonly ISerializer _serializer = new SerializerBuilder()
        .WithQuotingNecessaryStrings()
        .DisableAliases()
        .Build();

    /// <exception cref="ImportException">YAML không hợp lệ.</exception>
    public static JsonNode? Parse(string yaml)
    {
        try
        {
            return ToJson(_deserializer.Deserialize<object?>(yaml));
        }
        catch (YamlException ex)
        {
            throw new ImportException("Invalid YAML: " + ex.Message, ex);
        }
        catch (ArgumentException ex)
        {
            // JsonObject ném khi hai khoá YAML khác nhau (vd khoá phức hợp) ra cùng một chuỗi.
            throw new ImportException("Unsupported YAML (duplicate keys after conversion): " + ex.Message, ex);
        }
    }

    /// <summary>Mọi scalar thành chuỗi (YAML không phân biệt kiểu khi đọc không schema).</summary>
    private static JsonNode? ToJson(object? value) => value switch
    {
        null => null,
        IDictionary<object, object?> map => new JsonObject(map.Select(kv => new KeyValuePair<string, JsonNode?>(kv.Key.ToString() ?? string.Empty, ToJson(kv.Value)))),
        IList<object?> list => new JsonArray(list.Select(ToJson).ToArray()),
        _ => JsonValue.Create(value.ToString()),
    };

    public static string Write(JsonNode? node) => _serializer.Serialize(ToPlain(node));

    private static object? ToPlain(JsonNode? node) => node switch
    {
        null => null,
        JsonObject obj => obj.ToDictionary(kv => kv.Key, kv => ToPlain(kv.Value)),
        JsonArray arr => arr.Select(ToPlain).ToList(),
        JsonValue v when v.TryGetValue(out string? s) => s,
        JsonValue v when v.TryGetValue(out bool b) => b,
        JsonValue v when v.TryGetValue(out long l) => l,
        JsonValue v when v.TryGetValue(out double d) => d,
        _ => node.ToJsonString(),
    };
}
