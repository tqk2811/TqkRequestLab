using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Importers.Models;

/// <summary>
/// Dạng trung gian giữa định dạng ngoài (Postman, Insomnia, HAR...) và workspace.
/// Chuỗi trong request đã đổi về cú pháp biến của app (<c>{{name}}</c>).
/// </summary>
public class ImportedCollection
{
    public required ImportedFolder Root { get; set; }

    /// <summary>Tên collection (thường dùng làm tên folder khi nhập).</summary>
    public string Name
    {
        get => Root.Name;
        set => Root.Name = value;
    }

    public List<EnvironmentSettings> Environments { get; } = new();

    /// <summary>Phần không chuyển được (bỏ qua hoặc chuyển gần đúng), để báo người dùng.</summary>
    public List<string> Warnings { get; } = new();

    public static ImportedCollection Create(string name) => new() { Root = new ImportedFolder { Name = name } };
}
