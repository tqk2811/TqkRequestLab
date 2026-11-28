using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost.Interfaces;

/// <summary>Hỏi người dùng có cho AI làm một thay đổi không (vd hộp thoại xác nhận); cài đặt tự quyết khi nào cần hỏi.</summary>
public interface IChangeApprover
{
    /// <returns>true nếu được phép.</returns>
    Task<bool> ApproveAsync(ChangeRequest change, CancellationToken cancellationToken);
}
