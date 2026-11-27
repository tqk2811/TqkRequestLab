using Google.Protobuf;
using WKT = Google.Protobuf.WellKnownTypes;

namespace TqkRequestLab.Protocols.Grpc.Codec;

/// <summary>
/// Kiểu chuẩn của protobuf có cách biểu diễn JSON riêng (Timestamp là chuỗi RFC 3339, wrapper là giá trị trần...).
/// Các kiểu này có sẵn lớp sinh code trong Google.Protobuf, nên chuyển qua lại bằng <see cref="JsonParser"/>/<see cref="JsonFormatter"/>
/// thay vì tự cài từng quy tắc. <c>google.protobuf.Any</c> không nằm ở đây (cần bảng type) và được xử lý như message thường.
/// </summary>
internal static class WellKnownTypes
{
    private static readonly IReadOnlyDictionary<string, MessageParser> _parsers = new Dictionary<string, MessageParser>(StringComparer.Ordinal)
    {
        [WKT.Timestamp.Descriptor.FullName] = WKT.Timestamp.Parser,
        [WKT.Duration.Descriptor.FullName] = WKT.Duration.Parser,
        [WKT.Struct.Descriptor.FullName] = WKT.Struct.Parser,
        [WKT.Value.Descriptor.FullName] = WKT.Value.Parser,
        [WKT.ListValue.Descriptor.FullName] = WKT.ListValue.Parser,
        [WKT.FieldMask.Descriptor.FullName] = WKT.FieldMask.Parser,
        [WKT.Empty.Descriptor.FullName] = WKT.Empty.Parser,
        [WKT.DoubleValue.Descriptor.FullName] = WKT.DoubleValue.Parser,
        [WKT.FloatValue.Descriptor.FullName] = WKT.FloatValue.Parser,
        [WKT.Int64Value.Descriptor.FullName] = WKT.Int64Value.Parser,
        [WKT.UInt64Value.Descriptor.FullName] = WKT.UInt64Value.Parser,
        [WKT.Int32Value.Descriptor.FullName] = WKT.Int32Value.Parser,
        [WKT.UInt32Value.Descriptor.FullName] = WKT.UInt32Value.Parser,
        [WKT.BoolValue.Descriptor.FullName] = WKT.BoolValue.Parser,
        [WKT.StringValue.Descriptor.FullName] = WKT.StringValue.Parser,
        [WKT.BytesValue.Descriptor.FullName] = WKT.BytesValue.Parser,
    };

    public static bool TryGetParser(string fullName, out MessageParser parser) => _parsers.TryGetValue(fullName, out parser!);

    /// <summary>Giá trị mẫu dạng JSON cho template.</summary>
    public static string SampleJson(string fullName) => fullName switch
    {
        "google.protobuf.Timestamp" => "\"1970-01-01T00:00:00Z\"",
        "google.protobuf.Duration" => "\"0s\"",
        "google.protobuf.Struct" or "google.protobuf.Empty" => "{}",
        "google.protobuf.ListValue" => "[]",
        "google.protobuf.FieldMask" => "\"\"",
        "google.protobuf.BoolValue" => "false",
        "google.protobuf.StringValue" or "google.protobuf.BytesValue" => "\"\"",
        "google.protobuf.Value" => "null",
        _ => "0",
    };
}
