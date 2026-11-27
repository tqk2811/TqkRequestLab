using System.Globalization;
using System.Text.Json;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace TqkRequestLab.Protocols.Grpc.Codec;

/// <summary>
/// Mã hoá JSON (theo quy tắc proto3 JSON mapping) thành message protobuf nhị phân chỉ dựa vào descriptor, không cần lớp sinh code.
/// Tên field nhận cả <c>jsonName</c> (camelCase) lẫn tên gốc trong <c>.proto</c>. Field lạ thì ném <see cref="GrpcSchemaException"/>.
/// </summary>
public class JsonToProtobufWriter
{
    public byte[] Write(MessageDescriptor descriptor, string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            throw new GrpcSchemaException("Invalid JSON: " + ex.Message, ex);
        }
        using (doc) return Write(descriptor, doc.RootElement, descriptor.Name);
    }

    public byte[] Write(MessageDescriptor descriptor, JsonElement json) => Write(descriptor, json, descriptor.Name);

    private byte[] Write(MessageDescriptor descriptor, JsonElement json, string path)
    {
        if (WellKnownTypes.TryGetParser(descriptor.FullName, out MessageParser parser))
        {
            try
            {
                return parser.ParseJson(json.GetRawText()).ToByteArray();
            }
            catch (InvalidProtocolBufferException ex)
            {
                throw new GrpcSchemaException($"{path}: {ex.Message}", ex);
            }
            catch (InvalidJsonException ex)
            {
                throw new GrpcSchemaException($"{path}: {ex.Message}", ex);
            }
        }
        if (json.ValueKind == JsonValueKind.Null) return [];
        if (json.ValueKind != JsonValueKind.Object)
            throw new GrpcSchemaException($"{path}: expected an object for message {descriptor.FullName}.");

        using MemoryStream ms = new();
        CodedOutputStream output = new(ms);
        foreach (JsonProperty prop in json.EnumerateObject())
        {
            FieldDescriptor field = FindField(descriptor, prop.Name)
                ?? throw new GrpcSchemaException($"{path}: unknown field '{prop.Name}' in {descriptor.FullName}.");
            string fieldPath = path + "." + prop.Name;
            JsonElement value = prop.Value;
            if (value.ValueKind == JsonValueKind.Null && !IsNullValueType(field)) continue;

            if (field.IsMap)
            {
                if (value.ValueKind != JsonValueKind.Object) throw new GrpcSchemaException($"{fieldPath}: expected an object (map).");
                FieldDescriptor keyField = field.MessageType.FindFieldByNumber(1);
                FieldDescriptor valueField = field.MessageType.FindFieldByNumber(2);
                foreach (JsonProperty entry in value.EnumerateObject())
                {
                    using MemoryStream entryStream = new();
                    CodedOutputStream entryOut = new(entryStream);
                    WriteMapKey(entryOut, keyField, entry.Name, fieldPath);
                    WriteSingle(entryOut, valueField, entry.Value, fieldPath + "[" + entry.Name + "]");
                    entryOut.Flush();
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.LengthDelimited);
                    output.WriteBytes(ByteString.CopyFrom(entryStream.ToArray()));
                }
            }
            else if (field.IsRepeated)
            {
                if (value.ValueKind != JsonValueKind.Array) throw new GrpcSchemaException($"{fieldPath}: expected an array.");
                int i = 0;
                foreach (JsonElement item in value.EnumerateArray()) WriteSingle(output, field, item, $"{fieldPath}[{i++}]");
            }
            else
            {
                WriteSingle(output, field, value, fieldPath);
            }
        }
        output.Flush();
        return ms.ToArray();
    }

    private static bool IsNullValueType(FieldDescriptor field)
        => field.FieldType == FieldType.Message && field.MessageType.FullName == "google.protobuf.Value";

    private static FieldDescriptor? FindField(MessageDescriptor descriptor, string name)
        => descriptor.Fields.InDeclarationOrder().FirstOrDefault(f => f.JsonName == name)
           ?? descriptor.FindFieldByName(name);

    private void WriteMapKey(CodedOutputStream output, FieldDescriptor keyField, string key, string path)
    {
        // Khoá map trong JSON luôn là chuỗi; đổi về đúng kiểu của field khoá.
        if (keyField.FieldType is FieldType.Bool && key.ToLowerInvariant() is not ("true" or "false"))
            throw new GrpcSchemaException($"{path}: map key '{key}' is not a bool (true/false).");
        using JsonDocument doc = JsonDocument.Parse(keyField.FieldType is FieldType.String
            ? JsonSerializer.Serialize(key)
            : keyField.FieldType is FieldType.Bool ? key.ToLowerInvariant() : JsonSerializer.Serialize(key));
        WriteSingle(output, keyField, doc.RootElement, path + "{key}");
    }

    private void WriteSingle(CodedOutputStream output, FieldDescriptor field, JsonElement value, string path)
    {
        try
        {
            switch (field.FieldType)
            {
                case FieldType.Double:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Fixed64);
                    output.WriteDouble(ReadDouble(value));
                    break;
                case FieldType.Float:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Fixed32);
                    output.WriteFloat((float)ReadDouble(value));
                    break;
                case FieldType.Int64:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Varint);
                    output.WriteInt64(ReadInt64(value));
                    break;
                case FieldType.UInt64:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Varint);
                    output.WriteUInt64(ReadUInt64(value));
                    break;
                case FieldType.Int32:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Varint);
                    output.WriteInt32(checked((int)ReadInt64(value)));
                    break;
                case FieldType.Fixed64:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Fixed64);
                    output.WriteFixed64(ReadUInt64(value));
                    break;
                case FieldType.Fixed32:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Fixed32);
                    output.WriteFixed32(checked((uint)ReadUInt64(value)));
                    break;
                case FieldType.Bool:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Varint);
                    output.WriteBool(ReadBool(value));
                    break;
                case FieldType.String:
                    if (value.ValueKind != JsonValueKind.String) throw new FormatException("expected a string.");
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.LengthDelimited);
                    output.WriteString(value.GetString()!);
                    break;
                case FieldType.Bytes:
                    if (value.ValueKind != JsonValueKind.String) throw new FormatException("expected a base64 string.");
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.LengthDelimited);
                    output.WriteBytes(ByteString.FromBase64(NormalizeBase64(value.GetString()!)));
                    break;
                case FieldType.UInt32:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Varint);
                    output.WriteUInt32(checked((uint)ReadUInt64(value)));
                    break;
                case FieldType.SFixed32:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Fixed32);
                    output.WriteSFixed32(checked((int)ReadInt64(value)));
                    break;
                case FieldType.SFixed64:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Fixed64);
                    output.WriteSFixed64(ReadInt64(value));
                    break;
                case FieldType.SInt32:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Varint);
                    output.WriteSInt32(checked((int)ReadInt64(value)));
                    break;
                case FieldType.SInt64:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Varint);
                    output.WriteSInt64(ReadInt64(value));
                    break;
                case FieldType.Enum:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.Varint);
                    output.WriteEnum(ReadEnum(field.EnumType, value));
                    break;
                case FieldType.Message:
                    output.WriteTag(field.FieldNumber, WireFormat.WireType.LengthDelimited);
                    output.WriteBytes(ByteString.CopyFrom(Write(field.MessageType, value, path)));
                    break;
                default:
                    throw new FormatException($"field type {field.FieldType} is not supported.");
            }
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException)
        {
            throw new GrpcSchemaException($"{path}: {ex.Message}", ex);
        }
    }

    private static string NormalizeBase64(string s)
    {
        // proto3 JSON cho phép base64 kiểu URL-safe và thiếu dấu '='.
        string t = s.Replace('-', '+').Replace('_', '/');
        int pad = t.Length % 4;
        return pad == 0 ? t : t + new string('=', 4 - pad);
    }

    private static double ReadDouble(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.GetDouble(),
        JsonValueKind.String => v.GetString() switch
        {
            "NaN" => double.NaN,
            "Infinity" => double.PositiveInfinity,
            "-Infinity" => double.NegativeInfinity,
            string s => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture),
            null => 0,
        },
        _ => throw new FormatException("expected a number."),
    };

    private static long ReadInt64(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.TryGetInt64(out long l) ? l : checked((long)WholeNumber(v.GetDouble())),
        JsonValueKind.String => long.Parse(v.GetString()!, NumberStyles.Integer, CultureInfo.InvariantCulture),
        _ => throw new FormatException("expected an integer."),
    };

    /// <summary>Số nguyên viết dạng thực (<c>3.0</c>, <c>1e2</c>) thì nhận; có phần lẻ thì báo lỗi thay vì cắt im lặng.</summary>
    private static double WholeNumber(double d)
        => Math.Truncate(d) == d ? d : throw new FormatException($"expected an integer, got {d.ToString(CultureInfo.InvariantCulture)}.");

    private static ulong ReadUInt64(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.TryGetUInt64(out ulong l) ? l : checked((ulong)WholeNumber(v.GetDouble())),
        JsonValueKind.String => ulong.Parse(v.GetString()!, NumberStyles.Integer, CultureInfo.InvariantCulture),
        _ => throw new FormatException("expected an unsigned integer."),
    };

    private static bool ReadBool(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => bool.Parse(v.GetString()!),
        _ => throw new FormatException("expected true/false."),
    };

    private static int ReadEnum(EnumDescriptor type, JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Number) return v.GetInt32();
        if (v.ValueKind == JsonValueKind.String)
        {
            string name = v.GetString()!;
            EnumValueDescriptor? found = type.FindValueByName(name);
            if (found is not null) return found.Number;
            if (int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) return n;
            throw new FormatException($"unknown value '{name}' for enum {type.FullName}.");
        }
        throw new FormatException("expected an enum name or number.");
    }
}
