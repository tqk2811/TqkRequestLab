using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Interfaces;

/// <summary>Ghi <see cref="ImportedCollection"/> ra một định dạng ngoài.</summary>
public interface ICollectionExporter
{
    /// <summary>Mã định dạng ổn định (vd <c>postman</c>), dùng làm khoá chuỗi giao diện.</summary>
    string FormatId { get; }

    /// <summary>Đuôi file gợi ý, có dấu chấm (vd <c>.json</c>).</summary>
    string FileExtension { get; }

    string Write(ImportedCollection collection);
}
