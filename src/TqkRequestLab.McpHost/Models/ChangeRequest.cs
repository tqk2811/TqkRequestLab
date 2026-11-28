using TqkRequestLab.McpHost.Enums;

namespace TqkRequestLab.McpHost.Models;

/// <summary>Mô tả một thay đổi cần người dùng duyệt.</summary>
/// <param name="Target">Đối tượng bị đổi (đường dẫn, tên environment...).</param>
/// <param name="Detail">Thông tin thêm (tên mới, commit message...); null nếu không có.</param>
public record ChangeRequest(ChangeKind Kind, string Target, string? Detail = null);
