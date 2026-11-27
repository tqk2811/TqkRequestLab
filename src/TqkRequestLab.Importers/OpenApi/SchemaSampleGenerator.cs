using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace TqkRequestLab.Importers.OpenApi;

/// <summary>
/// Sinh dữ liệu mẫu từ JSON schema để điền sẵn body: ưu tiên example/default/enum, object lấy mọi property,
/// mảng một phần tử. Chặn đệ quy (schema tự tham chiếu) bằng độ sâu và danh sách schema đang dựng.
/// Mỗi lần sinh dùng một instance (giữ trạng thái chống lặp).
/// </summary>
public class SchemaSampleGenerator
{
    private const int MaxDepth = 6;

    private readonly HashSet<IOpenApiSchema> _visiting = new(ReferenceEqualityComparer.Instance);

    public JsonNode? Generate(IOpenApiSchema schema) => Generate(schema, 0);

    private JsonNode? Generate(IOpenApiSchema schema, int depth)
    {
        if (schema.Examples is { Count: > 0 } examples && examples[0] is not null) return examples[0]!.DeepClone();
#pragma warning disable CS0618 // OpenAPI 3.0/2.0 chỉ có 'example' đơn, thư viện vẫn nạp vào thuộc tính cũ này.
        if (schema.Example is not null) return schema.Example.DeepClone();
#pragma warning restore CS0618
        if (schema.Default is not null) return schema.Default.DeepClone();
        if (schema.Enum is { Count: > 0 } values && values[0] is not null) return values[0]!.DeepClone();
        if (depth > MaxDepth || !_visiting.Add(schema)) return null;
        try
        {
            if (schema.AllOf is { Count: > 0 } allOf)
            {
                JsonObject merged = new();
                foreach (IOpenApiSchema part in allOf)
                    if (Generate(part, depth + 1) is JsonObject obj)
                        foreach ((string k, JsonNode? v) in obj) merged[k] = v?.DeepClone();
                return merged;
            }
            IOpenApiSchema? variant = schema.OneOf?.FirstOrDefault() ?? schema.AnyOf?.FirstOrDefault();
            if (variant is not null) return Generate(variant, depth + 1);

            JsonSchemaType type = schema.Type ?? (schema.Properties is { Count: > 0 } ? JsonSchemaType.Object : schema.Items is not null ? JsonSchemaType.Array : 0);
            if (type.HasFlag(JsonSchemaType.Object))
            {
                JsonObject obj = new();
                foreach ((string name, IOpenApiSchema prop) in schema.Properties ?? new Dictionary<string, IOpenApiSchema>())
                    if (!prop.ReadOnly) obj[name] = Generate(prop, depth + 1);
                return obj;
            }
            if (type.HasFlag(JsonSchemaType.Array))
                return schema.Items is null ? new JsonArray() : new JsonArray(Generate(schema.Items, depth + 1));
            if (type.HasFlag(JsonSchemaType.String)) return JsonValue.Create(StringSample(schema.Format));
            if (type.HasFlag(JsonSchemaType.Integer)) return JsonValue.Create(0);
            if (type.HasFlag(JsonSchemaType.Number)) return JsonValue.Create(0.0);
            if (type.HasFlag(JsonSchemaType.Boolean)) return JsonValue.Create(true);
            return null;
        }
        finally
        {
            _visiting.Remove(schema);
        }
    }

    private static string StringSample(string? format) => format switch
    {
        "date-time" => "2024-01-01T00:00:00Z",
        "date" => "2024-01-01",
        "email" => "user@example.com",
        "uuid" => "00000000-0000-0000-0000-000000000000",
        "uri" or "url" => "https://example.com",
        _ => "string",
    };
}
