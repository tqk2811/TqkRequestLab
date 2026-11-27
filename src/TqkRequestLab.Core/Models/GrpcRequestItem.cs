using TqkRequestLab.Core.Enums;

namespace TqkRequestLab.Core.Models;

/// <summary>Request gRPC gọi động (không sinh code): mô tả message lấy từ <c>.proto</c> hoặc Server Reflection.</summary>
public class GrpcRequestItem : RequestItem
{
    public const string KindName = "grpc";

    /// <summary>Thư mục chứa file <c>.proto</c>, tương đối với gốc workspace; cũng là import path khi phân tích.</summary>
    public static readonly string ProtosDirectory = Path.Combine("grpc", "protos");

    public override string Kind => KindName;

    /// <summary>Địa chỉ server, vd <c>http://localhost:5000</c> (plaintext h2c) hoặc <c>https://...</c> (TLS).</summary>
    public string Url { get; set; } = string.Empty;

    public GrpcDescriptorSource Source { get; set; } = GrpcDescriptorSource.Reflection;

    /// <summary>File <c>.proto</c> tương đối với <c>grpc/protos</c> của workspace (hoặc đường dẫn tuyệt đối).</summary>
    public List<string> ProtoFiles { get; set; } = new();

    /// <summary>Tên đầy đủ của service, vd <c>greet.Greeter</c>.</summary>
    public string Service { get; set; } = string.Empty;

    public string Method { get; set; } = string.Empty;

    /// <summary>Message dạng JSON. Client/bidi streaming: một mảng JSON, mỗi phần tử là một message gửi đi.</summary>
    public string Body { get; set; } = "{}";

    /// <summary>Metadata gửi kèm (header gRPC).</summary>
    public Dictionary<string, string> Metadata { get; set; } = new();

    /// <summary>Bỏ qua lỗi chứng chỉ TLS (server dev tự ký).</summary>
    public bool IgnoreCertificateErrors { get; set; }

    /// <summary>Deadline tính bằng giây; null là không đặt.</summary>
    public int? DeadlineSeconds { get; set; }

    public override RequestItem Clone() => new GrpcRequestItem
    {
        Name = Name,
        Order = Order,
        Variables = new(Variables),
        Scripts = Scripts.Clone(),
        Url = Url,
        Source = Source,
        ProtoFiles = new(ProtoFiles),
        Service = Service,
        Method = Method,
        Body = Body,
        Metadata = new(Metadata),
        IgnoreCertificateErrors = IgnoreCertificateErrors,
        DeadlineSeconds = DeadlineSeconds,
    };
}
