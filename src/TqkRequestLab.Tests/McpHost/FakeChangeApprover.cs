using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.Tests.McpHost;

/// <summary>Người duyệt giả: trả lời cố định và ghi lại các thay đổi được hỏi.</summary>
internal sealed class FakeChangeApprover(bool approve) : IChangeApprover
{
    public List<ChangeRequest> Asked { get; } = new();

    public Task<bool> ApproveAsync(ChangeRequest change, CancellationToken cancellationToken)
    {
        Asked.Add(change);
        return Task.FromResult(approve);
    }
}
