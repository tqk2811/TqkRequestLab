using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TqkRequestLab.Importers.Helpers;

/// <summary>Đọc/ghi JSON bằng <see cref="JsonNode"/> cho các định dạng ngoài.</summary>
public static class JsonHelper
{
    private static readonly JsonSerializerOptions _writeOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonDocumentOptions _readOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>Parse JSON; trả null thay vì ném nếu không phải JSON.</summary>
    public static JsonNode? TryParse(string content)
    {
        string trimmed = content.TrimStart();
        if (trimmed.Length == 0 || (trimmed[0] != '{' && trimmed[0] != '[')) return null;
        try
        {
            return JsonNode.Parse(content, documentOptions: _readOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <exception cref="ImportException">Không phải JSON hợp lệ.</exception>
    public static JsonNode Parse(string content)
    {
        try
        {
            return JsonNode.Parse(content, documentOptions: _readOptions) ?? throw new ImportException("Empty JSON document.");
        }
        catch (JsonException ex)
        {
            throw new ImportException("Invalid JSON: " + ex.Message, ex);
        }
    }

    public static string Write(JsonNode node) => node.ToJsonString(_writeOptions);

    /// <summary>Lấy chuỗi của một nút (số/bool cũng đổi ra chuỗi); null nếu thiếu.</summary>
    public static string? Str(this JsonNode? node, string property)
        => node is JsonObject obj && obj.TryGetPropertyValue(property, out JsonNode? value) ? AsString(value) : null;

    public static string? AsString(JsonNode? value) => value switch
    {
        null => null,
        JsonValue v when v.TryGetValue(out string? s) => s,
        JsonValue v => v.ToJsonString(),
        _ => value.ToJsonString(),
    };

    public static bool Bool(this JsonNode? node, string property)
        => node is JsonObject obj && obj.TryGetPropertyValue(property, out JsonNode? value)
            && value is JsonValue v
            && ((v.TryGetValue(out bool b) && b)
                // Nút dựng từ YAML giữ mọi scalar dạng chuỗi.
                || (v.TryGetValue(out string? s) && string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)));

    public static JsonArray Arr(this JsonNode? node, string property)
        => node is JsonObject obj && obj.TryGetPropertyValue(property, out JsonNode? value) && value is JsonArray a ? a : [];

    public static JsonObject? Obj(this JsonNode? node, string property)
        => node is JsonObject obj && obj.TryGetPropertyValue(property, out JsonNode? value) ? value as JsonObject : null;
}
