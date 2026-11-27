using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Storage.Interfaces;

/// <summary>Đọc/ghi file <c>*.req.yaml</c> của một <see cref="RequestItem.Kind"/>. Thêm giao thức mới thì thêm codec mới.</summary>
public interface IRequestFileCodec
{
    string Kind { get; }

    RequestItem Read(string path);

    /// <returns>true nếu file được ghi.</returns>
    bool Write(string path, RequestItem request);
}
