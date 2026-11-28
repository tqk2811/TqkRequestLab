namespace TqkRequestLab.Importers.Models;

/// <summary>Kết quả <see cref="ContentImporter.Import"/>.</summary>
public sealed class ContentImportResult
{
    /// <summary>Mã định dạng đã nhận ra (vd <c>postman</c>, <c>curl</c>).</summary>
    public required string FormatId { get; init; }

    public required ImportedCollection Collection { get; init; }

    /// <summary>File request cuối cùng (cURL) hoặc thư mục collection vừa tạo; null nếu không tạo gì.</summary>
    public string? CreatedPath { get; init; }

    /// <summary>Secret đã chuyển sang <c>.secrets.local.yaml</c> (dạng <c>tên</c> hoặc <c>environment: tên</c>).</summary>
    public required IReadOnlyList<string> MovedSecrets { get; init; }
}
