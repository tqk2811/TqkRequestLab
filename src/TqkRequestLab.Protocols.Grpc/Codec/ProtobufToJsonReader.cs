using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace TqkRequestLab.Protocols.Grpc.Codec;

/// <summary>
/// Giải mã message protobuf nhị phân thành JSON (proto3 JSON mapping) chỉ dựa vào descriptor.
/// Chỉ in field có trên dây (giống mặc định của protoc); số 64-bit in dạng chuỗi, bytes dạng base64, enum theo tên.
/// Field không có trong descriptor bị bỏ qua.
/// </summary>
public class ProtobufToJsonReader
{
    private static readonly JsonWriterOptions _options = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Như <see cref="ToJson"/> nhưng không ném: message không giải mã được (descriptor lệch server, dữ liệu hỏng, kiểu chưa hỗ trợ)
    /// thành object đánh dấu <c>{"$decodeError": ..., "$base64": ...}</c> để một message hỏng không làm hỏng cả lượt gọi.
    /// </summary>
    public string ToJsonOrMarker(MessageDescriptor descriptor, byte[] data)
    {
        try
        {
            return ToJson(descriptor, data);
        }
        catch (Exception ex) when (ex is InvalidProtocolBufferException or InvalidOperationException or GrpcSchemaException or FormatException
                                       or ArgumentException or InvalidCastException or OverflowException)
        {
            using MemoryStream ms = new();
            using (Utf8JsonWriter writer = new(ms, _options))
            {
                writer.WriteStartObject();
                writer.WriteString("$decodeError", $"{descriptor.FullName}: {ex.Message}");
                writer.WriteString("$base64", Convert.ToBase64String(data));
                writer.WriteEndObject();
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    public string ToJson(MessageDescriptor descriptor, byte[] data)
    {
        using MemoryStream ms = new();
        using (Utf8JsonWriter writer = new(ms, _options)) WriteMessage(writer, descriptor, data);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private void WriteMessage(Utf8JsonWriter writer, MessageDescriptor descriptor, byte[] data)
    {
        if (WellKnownTypes.TryGetParser(descriptor.FullName, out MessageParser parser))
        {
            writer.WriteRawValue(JsonFormatter.Default.Format(parser.ParseFrom(data)));
            return;
        }

        SortedDictionary<int, (FieldDescriptor Field, List<object> Values)> fields = new();
        CodedInputStream input = new(data);
        uint tag;
        while ((tag = input.ReadTag()) != 0)
        {
            FieldDescriptor? field = descriptor.FindFieldByNumber(WireFormat.GetTagFieldNumber(tag));
            if (field is null)
            {
                input.SkipLastField();
                continue;
            }
            if (!fields.TryGetValue(field.FieldNumber, out var slot))
                fields[field.FieldNumber] = slot = (field, new List<object>());

            WireFormat.WireType wire = WireFormat.GetTagWireType(tag);
            if (field.IsRepeated && !field.IsMap && wire == WireFormat.WireType.LengthDelimited && IsPackable(field.FieldType))
            {
                CodedInputStream packed = new(input.ReadBytes().ToByteArray());
                while (!packed.IsAtEnd) slot.Values.Add(ReadValue(packed, field));
            }
            else
            {
                slot.Values.Add(ReadValue(input, field));
            }
        }

        writer.WriteStartObject();
        foreach ((FieldDescriptor field, List<object> values) in fields.Values)
        {
            writer.WritePropertyName(field.JsonName);
            if (field.IsMap)
            {
                FieldDescriptor keyField = field.MessageType.FindFieldByNumber(1);
                FieldDescriptor valueField = field.MessageType.FindFieldByNumber(2);
                writer.WriteStartObject();
                foreach (byte[] entry in values.Cast<byte[]>())
                {
                    (object? key, object? value) = ReadMapEntry(entry, keyField, valueField);
                    writer.WritePropertyName(key is null ? DefaultKey(keyField) : FormatKey(key));
                    if (value is null) WriteDefault(writer, valueField);
                    else WriteValue(writer, valueField, value);
                }
                writer.WriteEndObject();
            }
            else if (field.IsRepeated)
            {
                writer.WriteStartArray();
                foreach (object v in values) WriteValue(writer, field, v);
                writer.WriteEndArray();
            }
            else
            {
                WriteValue(writer, field, values[^1]);
            }
        }
        writer.WriteEndObject();
    }

    private static (object? Key, object? Value) ReadMapEntry(byte[] entry, FieldDescriptor keyField, FieldDescriptor valueField)
    {
        object? key = null, value = null;
        CodedInputStream input = new(entry);
        uint tag;
        while ((tag = input.ReadTag()) != 0)
        {
            int number = WireFormat.GetTagFieldNumber(tag);
            if (number == 1) key = ReadValue(input, keyField);
            else if (number == 2) value = ReadValue(input, valueField);
            else input.SkipLastField();
        }
        return (key, value);
    }

    private static string FormatKey(object key) => key switch
    {
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => key.ToString() ?? string.Empty,
    };

    private static string DefaultKey(FieldDescriptor keyField) => keyField.FieldType switch
    {
        FieldType.String => string.Empty,
        FieldType.Bool => "false",
        _ => "0",
    };

    private static bool IsPackable(FieldType type)
        => type is not (FieldType.String or FieldType.Bytes or FieldType.Message or FieldType.Group);

    private static object ReadValue(CodedInputStream input, FieldDescriptor field) => field.FieldType switch
    {
        FieldType.Double => input.ReadDouble(),
        FieldType.Float => input.ReadFloat(),
        FieldType.Int64 => input.ReadInt64(),
        FieldType.UInt64 => input.ReadUInt64(),
        FieldType.Int32 => input.ReadInt32(),
        FieldType.Fixed64 => input.ReadFixed64(),
        FieldType.Fixed32 => input.ReadFixed32(),
        FieldType.Bool => input.ReadBool(),
        FieldType.String => input.ReadString(),
        FieldType.Bytes => input.ReadBytes(),
        FieldType.UInt32 => input.ReadUInt32(),
        FieldType.SFixed32 => input.ReadSFixed32(),
        FieldType.SFixed64 => input.ReadSFixed64(),
        FieldType.SInt32 => input.ReadSInt32(),
        FieldType.SInt64 => input.ReadSInt64(),
        FieldType.Enum => input.ReadEnum(),
        FieldType.Message => input.ReadBytes().ToByteArray(),
        _ => throw new GrpcSchemaException($"Field type {field.FieldType} is not supported ({field.FullName})."),
    };

    private void WriteValue(Utf8JsonWriter writer, FieldDescriptor field, object value)
    {
        switch (value)
        {
            case byte[] message:
                WriteMessage(writer, field.MessageType, message);
                break;
            case ByteString bytes:
                writer.WriteStringValue(bytes.ToBase64());
                break;
            case string s:
                writer.WriteStringValue(s);
                break;
            case bool b:
                writer.WriteBooleanValue(b);
                break;
            case long or ulong:
                writer.WriteStringValue(((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
                break;
            case int i when field.FieldType == FieldType.Enum:
                EnumValueDescriptor? ev = field.EnumType.FindValueByNumber(i);
                if (ev is null) writer.WriteNumberValue(i);
                else writer.WriteStringValue(ev.Name);
                break;
            case int i:
                writer.WriteNumberValue(i);
                break;
            case uint u:
                writer.WriteNumberValue(u);
                break;
            case double d:
                WriteFloating(writer, d);
                break;
            case float f:
                WriteFloating(writer, f);
                break;
            default:
                writer.WriteStringValue(value.ToString());
                break;
        }
    }

    private static void WriteFloating(Utf8JsonWriter writer, double d)
    {
        if (double.IsNaN(d)) writer.WriteStringValue("NaN");
        else if (double.IsPositiveInfinity(d)) writer.WriteStringValue("Infinity");
        else if (double.IsNegativeInfinity(d)) writer.WriteStringValue("-Infinity");
        else writer.WriteNumberValue(d);
    }

    private void WriteDefault(Utf8JsonWriter writer, FieldDescriptor field)
    {
        switch (field.FieldType)
        {
            case FieldType.Message: WriteMessage(writer, field.MessageType, []); break;
            case FieldType.String or FieldType.Bytes: writer.WriteStringValue(string.Empty); break;
            case FieldType.Bool: writer.WriteBooleanValue(false); break;
            case FieldType.Enum: WriteValue(writer, field, 0); break;
            case FieldType.Int64 or FieldType.UInt64 or FieldType.Fixed64 or FieldType.SFixed64 or FieldType.SInt64: writer.WriteStringValue("0"); break;
            default: writer.WriteNumberValue(0); break;
        }
    }
}
