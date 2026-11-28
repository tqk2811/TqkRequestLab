using System.ComponentModel;
using ModelContextProtocol.Server;
using TqkRequestLab.McpHost.Enums;
using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost.Tools;

/// <summary>Tool git của workspace: trạng thái, diff, commit (commit hỏi người dùng nếu bật).</summary>
[McpServerToolType]
public sealed class GitTools
{
    private const int DefaultMaxDiffChars = 20000;

    private readonly IWorkspaceController _controller;
    private readonly ToolRunner _runner;

    public GitTools(IWorkspaceController controller, ToolRunner runner)
    {
        _controller = controller;
        _runner = runner;
    }

    [McpServerTool(Name = "git_status", ReadOnly = true, Idempotent = true)]
    [Description("Git status of the repository containing the workspace: branch, ahead/behind upstream, and changed files inside the workspace folder (paths relative to the repository root).")]
    public Task<string> GitStatus(CancellationToken cancellationToken)
        => _runner.RunAsync(() => _controller.GetGitStatusAsync(cancellationToken));

    [McpServerTool(Name = "git_diff", ReadOnly = true, Idempotent = true)]
    [Description("Unified diff of the working tree (files on disk) against HEAD for one file or for every changed file in the workspace folder (truncated when large). Unsaved edits in the app are not included and not saved.")]
    public Task<string> GitDiff(
        [Description("File path relative to the repository root (as returned by git_status), inside the workspace folder; omit for all changes.")] string? path = null,
        [Description("Maximum characters to return (default 20000).")] int max_chars = DefaultMaxDiffChars,
        CancellationToken cancellationToken = default)
        => _runner.RunAsync(async () =>
        {
            string diff = await _controller.GetGitDiffAsync(path, cancellationToken);
            int max = max_chars <= 0 ? DefaultMaxDiffChars : max_chars;
            return diff.Length <= max
                ? new { diff, truncated = false }
                : new { diff = ChangeSummary.Take(diff, max), truncated = true };
        });

    [McpServerTool(Name = "git_commit", Destructive = false)]
    [Description("Commit changed files (working tree content) inside the workspace folder to the current branch. Unsaved edits in the app are saved first. Does not push.")]
    public Task<string> GitCommit(
        [Description("Commit message.")] string message,
        [Description("Files to commit, relative to the repository root and inside the workspace folder; omit to commit every changed file in the workspace folder.")] string[]? paths = null,
        CancellationToken cancellationToken = default)
        => _runner.RunAsync(async () =>
        {
            // Lấy đúng danh sách file trước để hộp thoại xác nhận liệt kê chúng; commit đúng danh sách đã duyệt.
            IReadOnlyList<string> files = await _controller.GetGitCommitFilesAsync(paths, cancellationToken);
            return await _runner.ApproveThenRunAsync(new ChangeRequest(ChangeKind.GitCommit, ChangeSummary.FileList(files), message),
                async () => new { sha = await _controller.GitCommitAsync(message, files, cancellationToken), files }, cancellationToken);
        });
}
