using TqkRequestLab.Automation.Models;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Automation.Runner.Models;

/// <summary>Một request đã chạy trong lượt chạy collection.</summary>
/// <param name="Path">Đường hiển thị tính từ folder được chạy, vd <c>users/Get user</c>.</param>
public record CollectionRunItem(WorkspaceRequest Request, string Path, RequestRunResult Run, TimeSpan Elapsed)
{
    public bool Passed => Run.Passed;
}
