namespace TqkRequestLab.Core.Models;

/// <summary>Request dạng chung; mỗi giao thức có lớp con riêng, phân biệt bằng <see cref="Kind"/>.</summary>
public abstract class RequestItem
{
    /// <summary>Loại request, ghi ra YAML ở khoá <c>kind</c> (vd <c>http</c>).</summary>
    public abstract string Kind { get; }

    public required string Name { get; set; }

    /// <summary>Thứ tự trong folder; tên file không quyết định thứ tự.</summary>
    public int Order { get; set; }

    /// <summary>Biến cấp request, ưu tiên cao nhất.</summary>
    public Dictionary<string, string> Variables { get; set; } = new();

    /// <summary>Script JS (Jint) chạy trước khi gửi và sau khi nhận response.</summary>
    public RequestScripts Scripts { get; set; } = new();

    /// <summary>Bản sao sâu, dùng khi gộp phần kế thừa mà không đụng vào model đang sửa.</summary>
    public abstract RequestItem Clone();
}
