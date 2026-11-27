using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Protocols.Http;
using TqkRequestLab.Storage;
using TqkRequestLab.Wpf.Interfaces;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// ViewModel cửa sổ chính. Sở hữu và dispose <see cref="HttpRequestExecutor"/> và <see cref="WorkspaceWatcher"/>.
/// Request đang sửa được tự lưu khi chuyển sang request khác, khi gửi, khi Ctrl+S và khi đóng cửa sổ.
/// </summary>
public partial class MainViewModel : ObservableObject, IDisposable
{
    private static readonly EnvironmentOption _noEnvironment = new("(no environment)", null);

    private readonly IDialogService _dialogs;
    private readonly Dispatcher _dispatcher;
    private readonly HttpRequestExecutor _http = new();
    private WorkspaceStore? _store;
    private Workspace? _workspace;
    private WorkspaceWatcher? _watcher;
    private CancellationTokenSource? _sendCts;

    public MainViewModel(IDialogService dialogs, Dispatcher dispatcher)
    {
        _dialogs = dialogs;
        _dispatcher = dispatcher;
    }

    public ObservableCollection<TreeNodeViewModel> RootNodes { get; } = new();

    public ObservableCollection<EnvironmentOption> Environments { get; } = new();

    [ObservableProperty] private EnvironmentOption? _selectedEnvironment;
    [ObservableProperty] private TreeNodeViewModel? _selectedNode;
    [ObservableProperty] private RequestEditorViewModel? _editor;
    [ObservableProperty] private ResponseViewModel? _response;
    [ObservableProperty] private string _title = "TqkRequestLab";
    [ObservableProperty] private string _statusMessage = "Open a workspace folder to start.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelSendCommand))]
    private bool _isSending;

    public bool HasWorkspace => _workspace is not null;

    [RelayCommand]
    private void OpenFolder()
    {
        string? path = _dialogs.PickFolder("Open workspace folder");
        if (path is not null) OpenWorkspace(path);
    }

    /// <summary>Mở (và khởi tạo nếu chưa có) workspace tại <paramref name="path"/>.</summary>
    public void OpenWorkspace(string path)
    {
        SaveCurrent();
        _watcher?.Dispose();
        _watcher = null;
        try
        {
            WorkspaceStore store = new(path);
            store.Initialize();
            _store = store;
            _watcher = new WorkspaceWatcher(store.RootPath, store.Files);
            _watcher.Changed += paths => _dispatcher.BeginInvoke(() => OnExternalChange(paths));
            Editor = null;
            Response = null;
            Reload(null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError($"Cannot open workspace: {ex.Message}");
        }
    }

    private void OnExternalChange(IReadOnlyList<string> paths)
    {
        if (_store is null) return;
        if (Editor is { IsDirty: true } && paths.Any(p => string.Equals(p, Editor.Node.Path, StringComparison.OrdinalIgnoreCase)))
        {
            StatusMessage = "The open request changed on disk but has unsaved edits; save to overwrite or reload to discard.";
            return;
        }
        Reload(SelectedNode?.Path);
        StatusMessage = $"Reloaded after {paths.Count} external change(s).";
    }

    [RelayCommand]
    private void ReloadWorkspace()
    {
        if (Editor is not null) Editor.IsDirty = false;
        Reload(SelectedNode?.Path);
    }

    /// <summary>Nạp lại cây từ đĩa, giữ environment đang chọn và chọn lại nút có đường dẫn <paramref name="selectPath"/>.</summary>
    private void Reload(string? selectPath)
    {
        if (_store is null) return;
        string? envName = SelectedEnvironment?.Settings?.Name;
        string? editingPath = Editor is { IsDirty: true } ? Editor.Node.Path : null;
        RequestEditorViewModel? keepEditor = editingPath is not null ? Editor : null;

        _workspace = _store.Load();
        Title = $"{_workspace.Settings.Name} - TqkRequestLab";

        Environments.Clear();
        Environments.Add(_noEnvironment);
        foreach (EnvironmentSettings env in _workspace.Environments) Environments.Add(new EnvironmentOption(env.Name, env));
        SelectedEnvironment = (envName is null ? null : Environments.FirstOrDefault(e => e.Settings?.Name == envName))
            ?? (Environments.Count > 1 ? Environments[1] : _noEnvironment);

        HashSet<string> expanded = CollectExpanded(RootNodes);
        RootNodes.Clear();
        FolderNodeViewModel root = new(_workspace.Requests) { IsExpanded = true };
        foreach (TreeNodeViewModel child in root.Children) RootNodes.Add(child);
        RestoreExpanded(RootNodes, expanded);

        if (keepEditor is null)
        {
            Editor = null;
            TreeNodeViewModel? node = selectPath is null ? null : FindNode(RootNodes, selectPath);
            if (node is not null) node.IsSelected = true;
        }

        StatusMessage = _store.LoadErrors.Count == 0
            ? $"Loaded {_workspace.EnumerateRequests().Count()} request(s)."
            : $"Loaded with {_store.LoadErrors.Count} error(s): {_store.LoadErrors[0]}";
        OnPropertyChanged(nameof(HasWorkspace));
    }

    partial void OnSelectedNodeChanged(TreeNodeViewModel? oldValue, TreeNodeViewModel? newValue)
    {
        if (newValue is RequestNodeViewModel req)
        {
            if (Editor?.Node == req) return;
            SaveCurrent();
            Editor = req.Request.Request is HttpRequestItem ? new RequestEditorViewModel(req) : null;
            Response = null;
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (SaveCurrent()) StatusMessage = "Saved.";
    }

    /// <returns>true nếu có lưu.</returns>
    public bool SaveCurrent()
    {
        if (_store is null || Editor is not { IsDirty: true } editor) return false;
        try
        {
            editor.ApplyToModel();
            _store.SaveRequest(editor.Node.Request);
            editor.IsDirty = false;
            editor.Node.Refresh();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError($"Cannot save request: {ex.Message}");
            return false;
        }
    }

    private bool CanSend() => !IsSending && Editor is not null;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        if (_workspace is null || Editor is null) return;
        SaveCurrent();
        Editor.ApplyToModel();

        RequestExecutionContext context = new RequestContextBuilder(_workspace)
            .Build(Editor.Model, Editor.Node.Request.Parent, SelectedEnvironment?.Settings);

        _sendCts = new CancellationTokenSource();
        IsSending = true;
        StatusMessage = "Sending...";
        try
        {
            RequestResult result = await _http.ExecuteAsync(context, _sendCts.Token);
            Response = new ResponseViewModel(result);
            StatusMessage = result.Error ?? $"{result.StatusCode} in {Response.TimeText}";
            if (context.Variables is VariableResolver resolver && resolver.FindUnresolved(Editor.Model.Url) is { Count: > 0 } missing)
                StatusMessage += $" (unresolved variables in URL: {string.Join(", ", missing)})";
        }
        finally
        {
            IsSending = false;
            _sendCts.Dispose();
            _sendCts = null;
        }
    }

    private bool CanCancelSend() => IsSending;

    [RelayCommand(CanExecute = nameof(CanCancelSend))]
    private void CancelSend() => _sendCts?.Cancel();

    partial void OnEditorChanged(RequestEditorViewModel? value) => SendCommand.NotifyCanExecuteChanged();

    /// <summary>Folder đích khi tạo mới: folder đang chọn, folder chứa request đang chọn, hoặc gốc.</summary>
    private WorkspaceFolder? TargetFolder => SelectedNode switch
    {
        FolderNodeViewModel f => f.Folder,
        RequestNodeViewModel r => r.Request.Parent,
        _ => _workspace?.Requests,
    };

    [RelayCommand]
    private void NewRequest()
    {
        if (_store is null || TargetFolder is not { } folder) return;
        string? name = _dialogs.Prompt("New request", "Request name:", "New request");
        if (string.IsNullOrWhiteSpace(name)) return;
        SaveCurrent();
        WorkspaceRequest created = _store.CreateRequest(folder, new HttpRequestItem { Name = name.Trim() });
        Reload(created.FilePath);
    }

    [RelayCommand]
    private void NewFolder()
    {
        if (_store is null || TargetFolder is not { } parent) return;
        string? name = _dialogs.Prompt("New folder", "Folder name:", "New folder");
        if (string.IsNullOrWhiteSpace(name)) return;
        SaveCurrent();
        WorkspaceFolder created = _store.CreateFolder(parent, name.Trim());
        Reload(created.DirectoryPath);
    }

    private static HashSet<string> CollectExpanded(IEnumerable<TreeNodeViewModel> nodes)
    {
        HashSet<string> set = new(StringComparer.OrdinalIgnoreCase);
        foreach (FolderNodeViewModel f in nodes.OfType<FolderNodeViewModel>())
        {
            if (f.IsExpanded) set.Add(f.Path);
            set.UnionWith(CollectExpanded(f.Children));
        }
        return set;
    }

    private static void RestoreExpanded(IEnumerable<TreeNodeViewModel> nodes, HashSet<string> expanded)
    {
        foreach (FolderNodeViewModel f in nodes.OfType<FolderNodeViewModel>())
        {
            f.IsExpanded = expanded.Contains(f.Path);
            RestoreExpanded(f.Children, expanded);
        }
    }

    private static TreeNodeViewModel? FindNode(IEnumerable<TreeNodeViewModel> nodes, string path)
    {
        foreach (TreeNodeViewModel n in nodes)
        {
            if (string.Equals(n.Path, path, StringComparison.OrdinalIgnoreCase)) return n;
            if (n is FolderNodeViewModel f && FindNode(f.Children, path) is { } found)
            {
                f.IsExpanded = true;
                return found;
            }
        }
        return null;
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _sendCts?.Cancel();
        _http.Dispose();
    }
}
