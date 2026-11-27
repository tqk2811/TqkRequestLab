namespace TqkRequestLab.Core.Models;

/// <summary>Nội dung <c>_folder.yaml</c>: cấu hình kế thừa cho cả folder.</summary>
public class FolderSettings
{
    /// <summary>Tên hiển thị; trống thì dùng tên thư mục.</summary>
    public string? Name { get; set; }

    public int Order { get; set; }

    public Dictionary<string, string> Headers { get; set; } = new();

    public AuthSettings Auth { get; set; } = new();

    public Dictionary<string, string> Variables { get; set; } = new();
}
