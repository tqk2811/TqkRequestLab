using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Storage.Interfaces;

/// <summary>Đọc/ghi file request của một <see cref="RequestItem.Kind"/>. Thêm giao thức mới thì thêm codec mới.</summary>
public interface IRequestFileCodec
{
    string Kind { get; }

    /// <summary>Đuôi file của loại này, vd <c>.req.yaml</c>, <c>.grpc.yaml</c>.</summary>
    string FileSuffix { get; }

    RequestItem Read(string path);

    /// <returns>true nếu file được ghi.</returns>
    bool Write(string path, RequestItem request);
}
