using System.Windows.Threading;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.McpHost;
using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf.Services;

/// <summary>
/// Cài <see cref="IWorkspaceController"/> cho MCP server nhúng: mọi lời gọi (đến từ thread pool của Kestrel) được đưa về UI thread
/// rồi chạy đúng đường đi của <see cref="MainViewModel"/>. Không sở hữu <see cref="MainViewModel"/>.
/// Sau <see cref="Close"/> (app đang thoát) mọi lời gọi báo lỗi cho AI thay vì chạy vào view model đang dọn.
/// </summary>
public class McpWorkspaceController : IWorkspaceController
{
    private readonly MainViewModel _main;
    private readonly Dispatcher _dispatcher;
    private volatile bool _closed;

    public McpWorkspaceController(MainViewModel main, Dispatcher dispatcher)
    {
        _main = main;
        _dispatcher = dispatcher;
    }

    /// <summary>Gọi lúc thoát app, trước khi dừng server.</summary>
    public void Close() => _closed = true;

    /// <summary>Kiểm cả trước khi đưa sang UI thread lẫn lúc tới lượt chạy (lời gọi có thể đã xếp hàng trước khi đóng).</summary>
    private void ThrowIfClosed()
    {
        if (_closed || _dispatcher.HasShutdownStarted) throw new WorkspaceOperationException("TqkRequestLab is closing.");
    }

    private Task<T> Ui<T>(Func<T> action, CancellationToken cancellationToken)
    {
        ThrowIfClosed();
        return _dispatcher.InvokeAsync(() => { ThrowIfClosed(); return action(); }, DispatcherPriority.Normal, cancellationToken).Task;
    }

    private Task<T> UiAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        ThrowIfClosed();
        return _dispatcher.InvokeAsync(() => { ThrowIfClosed(); return action(); }, DispatcherPriority.Normal, cancellationToken).Task.Unwrap();
    }

    public Task<WorkspaceInfo> GetWorkspaceInfoAsync(CancellationToken cancellationToken)
        => Ui(_main.McpGetInfo, cancellationToken);

    public Task<TreeNodeInfo> GetTreeAsync(string? folderPath, int? maxDepth, CancellationToken cancellationToken)
        => Ui(() => _main.McpGetTree(folderPath, maxDepth), cancellationToken);

    public Task<RequestDefinition> GetRequestAsync(string path, CancellationToken cancellationToken)
        => Ui(() => _main.McpGetRequest(path), cancellationToken);

    public Task<EnvironmentListInfo> GetEnvironmentsAsync(CancellationToken cancellationToken)
        => Ui(_main.McpGetEnvironments, cancellationToken);

    public Task<RequestRunResult?> GetLastResultAsync(string path, CancellationToken cancellationToken)
        => Ui(() => _main.McpGetLastResult(path), cancellationToken);

    public Task<RequestRunResult> SendRequestAsync(string path, string? environment, CancellationToken cancellationToken)
        => UiAsync(() => _main.McpSendAsync(path, environment, cancellationToken), cancellationToken);

    public Task<CollectionRunSummary> RunFolderAsync(string? folderPath, string? environment, bool stopOnFailure, CancellationToken cancellationToken)
        => UiAsync(() => _main.McpRunFolderAsync(folderPath, environment, stopOnFailure, cancellationToken), cancellationToken);

    public Task<string> CreateRequestAsync(string? folderPath, string yaml, string? name, CancellationToken cancellationToken)
        => Ui(() => _main.McpCreateRequest(folderPath, yaml, name), cancellationToken);

    public Task UpdateRequestAsync(string path, string yaml, CancellationToken cancellationToken)
        => Ui(() => _main.McpUpdateRequest(path, yaml), cancellationToken);

    public Task DeleteRequestAsync(string path, CancellationToken cancellationToken)
        => Ui(() => _main.McpDeleteRequest(path), cancellationToken);

    public Task<string> CreateFolderAsync(string? parentPath, string name, CancellationToken cancellationToken)
        => Ui(() => _main.McpCreateFolder(parentPath, name), cancellationToken);

    public Task RenameFolderAsync(string path, string newName, CancellationToken cancellationToken)
        => Ui(() => _main.McpRenameFolder(path, newName), cancellationToken);

    public Task DeleteFolderAsync(string path, CancellationToken cancellationToken)
        => Ui(() => _main.McpDeleteFolder(path), cancellationToken);

    public Task UpsertEnvironmentAsync(EnvironmentUpdate update, CancellationToken cancellationToken)
        => Ui(() => _main.McpUpsertEnvironment(update), cancellationToken);

    public Task DeleteEnvironmentAsync(string name, CancellationToken cancellationToken)
        => Ui(() => _main.McpDeleteEnvironment(name), cancellationToken);

    public Task UpdateWorkspaceVariablesAsync(VariablesUpdate update, CancellationToken cancellationToken)
        => Ui(() => _main.McpUpdateWorkspaceVariables(update), cancellationToken);

    public Task<ImportInfo> ImportAsync(string? folderPath, string content, string? sourceName, CancellationToken cancellationToken)
        => Ui(() => _main.McpImport(folderPath, content, sourceName), cancellationToken);

    public Task<GitStatusInfo> GetGitStatusAsync(CancellationToken cancellationToken)
        => Ui(_main.McpGitStatus, cancellationToken);

    public Task<string> GetGitDiffAsync(string? path, CancellationToken cancellationToken)
        => Ui(() => _main.McpGitDiff(path), cancellationToken);

    public Task<IReadOnlyList<string>> GetGitCommitFilesAsync(IReadOnlyList<string>? paths, CancellationToken cancellationToken)
        => Ui(() => _main.McpGitCommitFiles(paths), cancellationToken);

    public Task<string> GitCommitAsync(string message, IReadOnlyList<string> files, CancellationToken cancellationToken)
        => Ui(() => _main.McpGitCommit(message, files), cancellationToken);
}
