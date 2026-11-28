using System.IO;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Runner;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.McpHost;
using TqkRequestLab.McpHost.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Thao tác cho MCP server nhúng (<see cref="Services.McpWorkspaceController"/> gọi, luôn trên UI thread).
/// Đọc từ cây đang hiển thị; sửa thì chạy trên bản nạp mới từ đĩa (không đụng object editor đang giữ) rồi đi qua
/// <see cref="OnExternalChange"/> như khi file đổi từ bên ngoài: editor không sửa thì nạp lại, editor đang sửa đúng file đó thì hỏi xung đột.
/// Gửi/chạy folder/diff không bao giờ lưu editor: chúng dùng bản trên đĩa (chỉ git_commit, sau khi người dùng duyệt, mới lưu như cửa sổ git).
/// Bản nạp mới dùng store riêng (chung <see cref="WorkspaceStore.Files"/> để watcher bỏ qua ghi của chính app) nên không xoá
/// <see cref="WorkspaceStore.LoadErrors"/> đang hiện trên giao diện.
/// </summary>
public partial class MainViewModel
{
    /// <summary>Kết quả gửi gần nhất theo file request (gửi từ giao diện, MCP hoặc chạy folder qua MCP); xoá khi mở workspace khác hoặc request bị xoá.</summary>
    private readonly Dictionary<string, RequestRunResult> _lastResults = new(StringComparer.OrdinalIgnoreCase);

    private (WorkspaceStore Store, Workspace Workspace) RequireWorkspace()
        => _store is not null && _workspace is not null
            ? (_store, _workspace)
            : throw new WorkspaceOperationException("No workspace is open in TqkRequestLab.");

    internal WorkspaceInfo McpGetInfo()
    {
        (WorkspaceStore store, Workspace workspace) = RequireWorkspace();
        return new WorkspaceSnapshotBuilder(workspace).BuildInfo(SelectedEnvironment?.Settings?.Name, Editor?.Node.Path, store.LoadErrors);
    }

    internal TreeNodeInfo McpGetTree(string? folderPath, int? maxDepth)
    {
        Workspace workspace = RequireWorkspace().Workspace;
        return new WorkspaceSnapshotBuilder(workspace).BuildTree(new WorkspacePathResolver(workspace).FindFolder(folderPath), maxDepth);
    }

    internal RequestDefinition McpGetRequest(string path)
    {
        (WorkspaceStore store, Workspace workspace) = RequireWorkspace();
        WorkspacePathResolver paths = new(workspace);
        WorkspaceRequest entry = paths.FindRequest(path);
        bool dirty = Editor is { IsDirty: true } editor && editor.Node.Request == entry;
        return new RequestDefinition
        {
            Path = paths.ToRelative(entry.FilePath),
            Kind = entry.Request.Kind,
            Name = entry.Request.Name,
            Yaml = dirty ? RenderEditor(Editor!) : store.RenderRequest(entry),
            HasUnsavedChanges = dirty,
        };
    }

    internal EnvironmentListInfo McpGetEnvironments()
        => new WorkspaceSnapshotBuilder(RequireWorkspace().Workspace).BuildEnvironments(SelectedEnvironment?.Settings?.Name);

    internal RequestRunResult? McpGetLastResult(string path)
    {
        WorkspaceRequest entry = new WorkspacePathResolver(RequireWorkspace().Workspace).FindRequest(path);
        return _lastResults.GetValueOrDefault(entry.FilePath);
    }

    /// <summary>
    /// Như nút Send nhưng gửi bản trên đĩa (không lưu editor), chạy cùng pipeline, biến runtime chép lại theo <see cref="RunPipelineAsync"/>.
    /// Request đang mở thì hiện response trên giao diện, trừ khi người dùng đang Send từ giao diện (không đè kết quả họ đang chờ).
    /// </summary>
    internal async Task<RequestRunResult> McpSendAsync(string path, string? environment, CancellationToken cancellationToken)
    {
        Workspace workspace = LoadFromDisk();
        WorkspaceRequest entry = new WorkspacePathResolver(workspace).FindRequest(path);
        if (entry.Request is WebSocketRequestItem)
            throw new WorkspaceOperationException("WebSocket requests keep an interactive connection and cannot be sent through MCP; open it in the app instead.");
        EnvironmentSettings? env = ResolveEnvironment(workspace, environment);
        RequestExecutionContext context = new RequestContextBuilder(workspace).Build(entry.Request, entry.Parent, env);
        RequestRunResult run = await RunPipelineAsync(context, null, cancellationToken);
        _lastResults[entry.FilePath] = run;
        if (!IsSending && Editor is { } editor && string.Equals(editor.Node.Path, entry.FilePath, StringComparison.OrdinalIgnoreCase))
            Response = new ResponseViewModel(run);
        StatusMessage = _loc.Format("Status.McpSent", entry.Request.Name);
        return run;
    }

    /// <summary>
    /// Như cửa sổ Run folder (chạy trên UI thread, cùng pipeline, bản trên đĩa): biến runtime bắt đầu rỗng và không giữ lại sau khi chạy,
    /// giống <see cref="CollectionRunner"/> của cửa sổ đó.
    /// </summary>
    internal async Task<CollectionRunSummary> McpRunFolderAsync(string? folderPath, string? environment, bool stopOnFailure, CancellationToken cancellationToken)
    {
        Workspace workspace = LoadFromDisk();
        WorkspaceFolder folder = new WorkspacePathResolver(workspace).FindFolder(folderPath);
        EnvironmentSettings? env = ResolveEnvironment(workspace, environment);
        CollectionRunSummary summary = await new CollectionRunner(CreatePipeline()) { StopOnFailure = stopOnFailure }
            .RunAsync(workspace, folder, env, null, cancellationToken);
        foreach (CollectionRunItem item in summary.Items) _lastResults[item.Request.FilePath] = item.Run;
        StatusMessage = _loc.Format("Status.McpRan", folder.Parent is null ? workspace.Settings.Name : folder.DisplayName, summary.PassedCount, summary.Items.Count);
        return summary;
    }

    internal string McpCreateRequest(string? folderPath, string yaml, string? name)
        => Mutate(m => m.CreateRequest(folderPath, yaml, name), created => [created]);

    internal string McpUpdateRequest(string path, string yaml)
        => Mutate(m => m.UpdateRequest(path, yaml), file => [file]);

    internal string McpDeleteRequest(string path)
        => Mutate(m => m.DeleteRequest(path), file => [file]);

    internal string McpCreateFolder(string? parentPath, string name)
        => Mutate(m => m.CreateFolder(parentPath, name), _ => []);

    internal bool McpRenameFolder(string path, string newName)
        => Mutate(m => { m.RenameFolder(path, newName); return true; }, _ => []);

    internal IReadOnlyList<string> McpDeleteFolder(string path)
        => Mutate(m => m.DeleteFolder(path), files => files);

    internal bool McpUpsertEnvironment(EnvironmentUpdate update)
        => Mutate(m => { m.UpsertEnvironment(update); return true; }, _ => []);

    internal bool McpDeleteEnvironment(string name)
        => Mutate(m => { m.DeleteEnvironment(name); return true; }, _ => []);

    internal bool McpUpdateWorkspaceVariables(VariablesUpdate update)
        => Mutate(m => { m.UpdateWorkspaceVariables(update); return true; }, _ => []);

    /// <summary>Nhập như nút Import (cùng <see cref="Importers.ContentImporter"/>); lỗi giữa chừng vẫn nạp lại để cây khớp đĩa.</summary>
    internal ImportInfo McpImport(string? folderPath, string content, string? sourceName)
    {
        try
        {
            return Mutate(m => m.Import(_formats, folderPath, content, sourceName), _ => []);
        }
        catch (Exception ex) when (ex is not WorkspaceOperationException)
        {
            OnExternalChange([]);
            throw;
        }
    }

    internal GitStatusInfo McpGitStatus() => new WorkspaceGit(RequireWorkspace().Workspace.RootPath).GetStatus();

    internal string McpGitDiff(string? path) => new WorkspaceGit(RequireWorkspace().Workspace.RootPath).GetDiff(path);

    internal IReadOnlyList<string> McpGitCommitFiles(IReadOnlyList<string>? paths)
        => new WorkspaceGit(RequireWorkspace().Workspace.RootPath).ResolveCommitFiles(paths);

    /// <summary>Như cửa sổ git: lưu editor trước khi commit (người dùng đã duyệt danh sách file).</summary>
    internal string McpGitCommit(string message, IReadOnlyList<string> files)
    {
        RequireNoConflictDialog();
        SaveCurrent();
        string sha = new WorkspaceGit(RequireWorkspace().Workspace.RootPath).Commit(message, files);
        StatusMessage = _loc.Format("Git.Committed", sha[..7]);
        return sha;
    }

    /// <summary>
    /// Sửa trên bản workspace nạp mới từ đĩa, rồi báo các file bị đụng qua <see cref="OnExternalChange"/>
    /// (ghi của chính app không được watcher báo lại). Đường dẫn trả về đổi sang dạng tương đối workspace.
    /// </summary>
    private T Mutate<T>(Func<WorkspaceMutator, T> action, Func<T, IReadOnlyList<string>> touched)
    {
        RequireNoConflictDialog();
        WorkspaceStore store = CreateDetachedStore();
        WorkspaceMutator mutator = new(store, store.Load());
        T result = action(mutator);
        OnExternalChange(touched(result));
        StatusMessage = _loc["Status.McpChanged"];
        return result switch
        {
            string full when Path.IsPathRooted(full) => (T)(object)mutator.Paths.ToRelative(full),
            IReadOnlyList<string> files => (T)(object)files.Select(mutator.Paths.ToRelative).ToList(),
            _ => result,
        };
    }

    /// <summary>
    /// Hộp thoại xung đột đang mở (lời gọi MCP chạy trong vòng lặp lồng của hộp thoại modal): chưa sửa được,
    /// vì <see cref="OnExternalChange"/> sẽ bỏ qua thông báo và cây sẽ lệch đĩa.
    /// </summary>
    private void RequireNoConflictDialog()
    {
        if (_resolvingConflict)
            throw new WorkspaceOperationException("The user is resolving an edit conflict in TqkRequestLab; retry this change after the dialog is closed.");
    }

    /// <summary>Store riêng cùng thư mục và cùng <see cref="WorkspaceStore.Files"/> (watcher vẫn bỏ qua ghi của app), không đụng LoadErrors của store chính.</summary>
    private WorkspaceStore CreateDetachedStore()
    {
        WorkspaceStore store = RequireWorkspace().Store;
        return new WorkspaceStore(store.RootPath, store.Files, null);
    }

    /// <summary>Workspace nạp mới từ đĩa: bản người dùng đã lưu, không gồm chỉnh sửa chưa lưu trong editor.</summary>
    private Workspace LoadFromDisk() => CreateDetachedStore().Load();

    /// <summary>null = environment đang chọn (tìm theo tên trong <paramref name="workspace"/>); chuỗi rỗng = không dùng environment.</summary>
    private EnvironmentSettings? ResolveEnvironment(Workspace workspace, string? name)
    {
        name ??= SelectedEnvironment?.Settings?.Name;
        if (name is null || name.Trim().Length == 0) return null;
        return workspace.Environments.FirstOrDefault(e => string.Equals(e.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new WorkspaceOperationException($"Environment '{name}' not found. Available: {string.Join(", ", workspace.Environments.Select(e => e.Name))}.");
    }
}
