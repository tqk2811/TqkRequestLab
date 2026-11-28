using TqkRequestLab.Core.Models;

namespace TqkRequestLab.McpHost;

/// <summary>
/// Đổi qua lại giữa đường dẫn tương đối gốc workspace (phân cách <c>/</c>, dạng AI dùng) và nút trong cây <see cref="Workspace"/>.
/// Folder gốc (<c>requests/</c>) nhận chuỗi rỗng, <c>/</c> hoặc <c>requests</c>. Đường dẫn ra ngoài workspace bị từ chối.
/// </summary>
public class WorkspacePathResolver
{
    private readonly Workspace _workspace;

    public WorkspacePathResolver(Workspace workspace)
    {
        _workspace = workspace;
    }

    public string ToRelative(string fullPath)
        => Path.GetRelativePath(_workspace.RootPath, fullPath).Replace('\\', '/');

    /// <exception cref="WorkspaceOperationException">Không có folder đó.</exception>
    public WorkspaceFolder FindFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Trim() is "/" or ".") return _workspace.Requests;
        string full = ToFull(path);
        return Find(_workspace.Requests, full) ?? throw new WorkspaceOperationException($"Folder '{path}' not found. Use list_tree to see valid paths.");

        static WorkspaceFolder? Find(WorkspaceFolder folder, string full)
        {
            if (SamePath(folder.DirectoryPath, full)) return folder;
            foreach (WorkspaceFolder child in folder.Folders)
                if (Find(child, full) is { } found) return found;
            return null;
        }
    }

    /// <exception cref="WorkspaceOperationException">Không có request đó.</exception>
    public WorkspaceRequest FindRequest(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new WorkspaceOperationException("Request path is empty.");
        string full = ToFull(path);
        return _workspace.EnumerateRequests().FirstOrDefault(r => SamePath(r.FilePath, full))
            ?? throw new WorkspaceOperationException($"Request '{path}' not found. Use list_tree to see valid paths.");
    }

    private string ToFull(string path)
    {
        string full = Path.GetFullPath(Path.Combine(_workspace.RootPath, path.Trim().TrimStart('/', '\\')));
        string root = Path.GetFullPath(_workspace.RootPath).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        if (!(full + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new WorkspaceOperationException($"Path '{path}' is outside the workspace.");
        return full;
    }

    private static bool SamePath(string a, string b)
        => string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
}
