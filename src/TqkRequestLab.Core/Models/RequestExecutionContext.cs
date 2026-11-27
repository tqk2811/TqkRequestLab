using TqkRequestLab.Core.Interfaces;

namespace TqkRequestLab.Core.Models;

/// <summary>Đầu vào cho <see cref="IRequestExecutor"/>.</summary>
/// <param name="Request">Bản sao request đã gộp header/auth kế thừa từ folder; chuỗi còn nguyên biến.</param>
/// <param name="Variables">Bộ thay biến theo đúng thứ tự ưu tiên.</param>
public record RequestExecutionContext(RequestItem Request, IVariableResolver Variables)
{
    /// <summary>Thư mục gốc workspace (để tìm file đi kèm như <c>grpc/protos</c>); null khi chạy ngoài workspace.</summary>
    public string? WorkspaceRoot { get; init; }

    /// <summary>
    /// Gọi mỗi khi có tin nhắn stream mới, trên thread của executor (không phải UI thread).
    /// Không được ném lỗi.
    /// </summary>
    public Action<StreamMessage>? OnMessage { get; init; }
}
