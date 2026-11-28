using System.Text;
using TqkRequestLab.Git;
using TqkRequestLab.Git.Models;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost;

/// <summary>
/// Trạng thái/diff/commit git của workspace cho AI, qua <see cref="GitRepositoryService"/> (mở và đóng repo mỗi lần gọi).
/// Repo có thể rộng hơn workspace (workspace là thư mục con): mọi thao tác chỉ thấy và chỉ commit file nằm trong thư mục workspace.
/// Đường dẫn vào/ra vẫn tương đối gốc repo, phân cách <c>/</c>.
/// </summary>
public class WorkspaceGit
{
    private readonly string _workspaceRoot;

    public WorkspaceGit(string workspaceRoot)
    {
        _workspaceRoot = Path.GetFullPath(workspaceRoot);
    }

    public GitStatusInfo GetStatus()
    {
        using GitRepositoryService git = Open();
        (int Ahead, int Behind)? tracking = git.Tracking;
        return new GitStatusInfo
        {
            Branch = git.BranchName,
            Ahead = tracking?.Ahead,
            Behind = tracking?.Behind,
            Changes = ScopedChanges(git).Select(c => new GitChangeInfo(c.Path, c.Kind.ToString().ToLowerInvariant())).ToList(),
        };
    }

    /// <exception cref="WorkspaceOperationException">Đường dẫn tuyệt đối, có <c>..</c>, hoặc nằm ngoài workspace.</exception>
    public string GetDiff(string? path)
    {
        using GitRepositoryService git = Open();
        if (!string.IsNullOrWhiteSpace(path)) return git.GetDiff(Normalize(git, path));
        StringBuilder sb = new();
        foreach (GitFileChange change in ScopedChanges(git)) sb.Append(git.GetDiff(change.Path));
        return sb.ToString();
    }

    /// <summary>Đúng danh sách file sẽ commit (để hỏi người dùng trước): <paramref name="paths"/> đã chuẩn hoá, hoặc mọi file thay đổi trong workspace.</summary>
    /// <exception cref="WorkspaceOperationException">Có đường dẫn nằm ngoài workspace, hoặc không có file nào.</exception>
    public IReadOnlyList<string> ResolveCommitFiles(IReadOnlyList<string>? paths)
    {
        using GitRepositoryService git = Open();
        List<string> files = paths is { Count: > 0 }
            ? paths.Select(p => Normalize(git, p)).Distinct(StringComparer.Ordinal).ToList()
            : ScopedChanges(git).Select(c => c.Path).ToList();
        return files.Count > 0 ? files : throw new WorkspaceOperationException("No changed files in the workspace to commit.");
    }

    /// <param name="files">Danh sách đã duyệt (thường lấy từ <see cref="ResolveCommitFiles"/>); vẫn kiểm lại phạm vi.</param>
    /// <exception cref="GitException">Chưa cấu hình user, có xung đột, hoặc không có gì để commit.</exception>
    public string Commit(string message, IReadOnlyList<string> files)
    {
        using GitRepositoryService git = Open();
        return git.Commit(message, files.Select(p => Normalize(git, p)).ToList());
    }

    private IEnumerable<GitFileChange> ScopedChanges(GitRepositoryService git)
    {
        string prefix = Prefix(git);
        return git.GetChanges().Where(c => c.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Thư mục workspace tương đối gốc repo, dạng <c>a/b/</c> (chuỗi rỗng nếu workspace là gốc repo).</summary>
    private string Prefix(GitRepositoryService git)
    {
        string relative = Path.GetRelativePath(git.WorkingDirectory, _workspaceRoot).Replace('\\', '/');
        return relative is "." or "" ? string.Empty : relative.TrimEnd('/') + "/";
    }

    /// <summary>Chuẩn hoá đường dẫn AI đưa vào (tương đối gốc repo) và buộc nó nằm trong workspace.</summary>
    private string Normalize(GitRepositoryService git, string path)
    {
        string trimmed = path.Trim();
        if (trimmed.Length == 0 || Path.IsPathRooted(trimmed) || trimmed.Contains(':'))
            throw new WorkspaceOperationException($"Invalid path '{path}': use a path relative to the repository root.");
        string[] segments = trimmed.Split('/', '\\').Where(s => s.Length > 0 && s != ".").ToArray();
        if (segments.Length == 0 || segments.Contains(".."))
            throw new WorkspaceOperationException($"Invalid path '{path}': '..' is not allowed.");
        string normalized = string.Join('/', segments);
        if (!normalized.StartsWith(Prefix(git), StringComparison.OrdinalIgnoreCase))
            throw new WorkspaceOperationException($"'{path}' is outside the workspace folder.");
        return normalized;
    }

    private GitRepositoryService Open()
        => GitRepositoryService.TryOpen(_workspaceRoot) ?? throw new WorkspaceOperationException("The workspace is not inside a git repository.");
}
