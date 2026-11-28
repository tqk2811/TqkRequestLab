using System.Text;
using TqkRequestLab.Git;
using TqkRequestLab.Git.Models;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost;

/// <summary>Trạng thái/diff/commit git của workspace cho AI, qua <see cref="GitRepositoryService"/> (mở và đóng repo mỗi lần gọi).</summary>
public class WorkspaceGit
{
    private readonly string _workspaceRoot;

    public WorkspaceGit(string workspaceRoot)
    {
        _workspaceRoot = workspaceRoot;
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
            Changes = git.GetChanges().Select(c => new GitChangeInfo(c.Path, c.Kind.ToString().ToLowerInvariant())).ToList(),
        };
    }

    public string GetDiff(string? path)
    {
        using GitRepositoryService git = Open();
        if (!string.IsNullOrWhiteSpace(path)) return git.GetDiff(path.Trim());
        StringBuilder sb = new();
        foreach (GitFileChange change in git.GetChanges()) sb.Append(git.GetDiff(change.Path));
        return sb.ToString();
    }

    /// <exception cref="GitException">Chưa cấu hình user, có xung đột, hoặc không có gì để commit.</exception>
    public string Commit(string message, IReadOnlyList<string>? paths)
    {
        using GitRepositoryService git = Open();
        IEnumerable<string> files = paths is { Count: > 0 } ? paths : git.GetChanges().Select(c => c.Path);
        return git.Commit(message, files);
    }

    private GitRepositoryService Open()
        => GitRepositoryService.TryOpen(_workspaceRoot) ?? throw new WorkspaceOperationException("The workspace is not inside a git repository.");
}
