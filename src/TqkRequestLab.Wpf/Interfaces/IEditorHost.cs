using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.Interfaces;

/// <summary>Thứ editor cần từ cửa sổ chính để tự gọi server (nạp schema gRPC, kết nối MCP) ngoài lúc bấm Send.</summary>
public interface IEditorHost
{
    /// <summary>Gộp kế thừa folder và biến theo environment đang chọn cho một bản nháp của request đang sửa.</summary>
    RequestExecutionContext BuildContext(RequestItem draft, WorkspaceFolder folder);

    /// <summary>Thư mục gốc workspace đang mở.</summary>
    string? WorkspaceRoot { get; }

    /// <summary>Đang có lượt Send chạy (có thể đang dùng kết nối sống của editor).</summary>
    bool IsSending { get; }
}
