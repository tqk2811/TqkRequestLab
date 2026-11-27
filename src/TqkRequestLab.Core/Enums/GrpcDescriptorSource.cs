namespace TqkRequestLab.Core.Enums;

/// <summary>Nguồn lấy mô tả service/message của request gRPC.</summary>
public enum GrpcDescriptorSource
{
    /// <summary>Hỏi server qua gRPC Server Reflection.</summary>
    Reflection,

    /// <summary>Nạp file <c>.proto</c> trong workspace lúc chạy.</summary>
    ProtoFiles,
}
