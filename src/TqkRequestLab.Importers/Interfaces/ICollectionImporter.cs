using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Interfaces;

/// <summary>Đọc một định dạng ngoài thành <see cref="ImportedCollection"/>.</summary>
public interface ICollectionImporter
{
    /// <summary>Mã định dạng ổn định (vd <c>postman</c>), dùng làm khoá chuỗi giao diện.</summary>
    string FormatId { get; }

    /// <summary>Đoán nhanh nội dung có thuộc định dạng này không (không ném lỗi).</summary>
    bool CanRead(string content);

    /// <exception cref="ImportException">Nội dung không hợp lệ.</exception>
    ImportedCollection Read(string content, string? sourceName = null);
}
