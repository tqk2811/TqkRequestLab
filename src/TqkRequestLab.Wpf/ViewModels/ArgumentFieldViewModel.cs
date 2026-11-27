using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Một ô nhập đối số sinh từ JSON Schema của tool (hoặc danh sách đối số của prompt).
/// Giá trị gõ dạng chữ; khi dựng JSON thì đổi theo <see cref="Type"/>: số/boolean/object/array mà gõ đúng cú pháp JSON thì giữ kiểu, sai thì gửi như chuỗi.
/// </summary>
public partial class ArgumentFieldViewModel : ObservableObject
{
    public ArgumentFieldViewModel(string name, string type, string? description, bool required)
    {
        Name = name;
        Type = string.IsNullOrEmpty(type) ? "string" : type;
        Description = description;
        Required = required;
    }

    public string Name { get; }

    /// <summary>Kiểu JSON Schema (<c>string</c>, <c>integer</c>, <c>number</c>, <c>boolean</c>, <c>object</c>, <c>array</c>).</summary>
    public string Type { get; }

    public string? Description { get; }

    public bool Required { get; }

    public string Label => Required ? Name + " *" : Name;

    [ObservableProperty] private string _value = string.Empty;

    /// <summary>null nghĩa là bỏ qua (để trống và không bắt buộc).</summary>
    public JsonNode? ToJson(out bool include)
    {
        include = Required || !string.IsNullOrEmpty(Value);
        if (!include) return null;
        if (Type == "string") return JsonValue.Create(Value);
        try
        {
            JsonNode? node = JsonNode.Parse(Value);
            bool matches = Type switch
            {
                "integer" or "number" => node is JsonValue v && v.GetValueKind() == JsonValueKind.Number,
                "boolean" => node is JsonValue b && b.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
                "object" => node is JsonObject,
                "array" => node is JsonArray,
                _ => true,
            };
            return matches ? node : JsonValue.Create(Value);
        }
        catch (JsonException)
        {
            return JsonValue.Create(Value);
        }
    }

    /// <summary>Đặt giá trị từ JSON đã có (chuỗi hiện nguyên văn, kiểu khác hiện dạng JSON).</summary>
    public void SetFromJson(JsonNode? node)
        => Value = node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : node?.ToJsonString() ?? string.Empty;
}
