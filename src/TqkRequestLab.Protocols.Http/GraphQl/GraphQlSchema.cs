using TqkRequestLab.Protocols.Http.GraphQl.Models;
using System.Text.Json;

namespace TqkRequestLab.Protocols.Http.GraphQl;

/// <summary>
/// Schema rút gọn từ kết quả introspection, đủ để gợi ý: tên type, field của từng type (kèm type trả về), tên type gốc query/mutation/subscription.
/// </summary>
public class GraphQlSchema
{
    public string? QueryType { get; init; }

    public string? MutationType { get; init; }

    public string? SubscriptionType { get; init; }

    /// <summary>Tên type → field (bỏ type nội bộ <c>__*</c>).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<GraphQlField>> Types { get; init; } = new Dictionary<string, IReadOnlyList<GraphQlField>>();

    /// <summary>Đọc từ JSON response introspection (<c>{"data":{"__schema":...}}</c>).</summary>
    /// <exception cref="FormatException">JSON không có <c>data.__schema</c>.</exception>
    public static GraphQlSchema Parse(ReadOnlySpan<byte> json)
    {
        Utf8JsonReader reader = new(json);
        using JsonDocument doc = JsonDocument.ParseValue(ref reader);
        if (!doc.RootElement.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("__schema", out JsonElement schema))
            throw new FormatException("Response has no data.__schema.");

        Dictionary<string, IReadOnlyList<GraphQlField>> types = new();
        if (schema.TryGetProperty("types", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement t in list.EnumerateArray())
            {
                string? name = Str(t, "name");
                if (name is null || name.StartsWith("__", StringComparison.Ordinal)) continue;
                List<GraphQlField> fields = new();
                foreach (string key in new[] { "fields", "inputFields" })
                {
                    if (!t.TryGetProperty(key, out JsonElement fs) || fs.ValueKind != JsonValueKind.Array) continue;
                    foreach (JsonElement f in fs.EnumerateArray())
                        if (Str(f, "name") is { } fname)
                            fields.Add(new GraphQlField(fname, f.TryGetProperty("type", out JsonElement ft) ? FormatType(ft) : "?", Str(f, "description")));
                }
                types[name] = fields;
            }
        }
        return new GraphQlSchema
        {
            QueryType = RootName(schema, "queryType"),
            MutationType = RootName(schema, "mutationType"),
            SubscriptionType = RootName(schema, "subscriptionType"),
            Types = types,
        };
    }

    /// <summary>Tên type trần (bỏ <c>!</c>, <c>[]</c>) của một field trên type cha, để đi tiếp vào selection lồng.</summary>
    public string? FindFieldType(string parentType, string fieldName)
    {
        if (!Types.TryGetValue(parentType, out IReadOnlyList<GraphQlField>? fields)) return null;
        GraphQlField? f = fields.FirstOrDefault(x => x.Name == fieldName);
        return f is null ? null : f.TypeName.Trim('[', ']', '!');
    }

    private static string? RootName(JsonElement schema, string key)
        => schema.TryGetProperty(key, out JsonElement t) && t.ValueKind == JsonValueKind.Object ? Str(t, "name") : null;

    private static string? Str(JsonElement e, string key)
        => e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Dạng SDL của type ref lồng nhau, vd <c>[User!]!</c>.</summary>
    private static string FormatType(JsonElement t)
    {
        string? kind = Str(t, "kind");
        JsonElement of = t.TryGetProperty("ofType", out JsonElement o) ? o : default;
        return kind switch
        {
            "NON_NULL" when of.ValueKind == JsonValueKind.Object => FormatType(of) + "!",
            "LIST" when of.ValueKind == JsonValueKind.Object => "[" + FormatType(of) + "]",
            _ => Str(t, "name") ?? "?",
        };
    }
}
