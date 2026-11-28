using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TqkRequestLab.Automation;
using TqkRequestLab.Automation.Helpers;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.OAuth2;
using TqkRequestLab.Automation.OAuth2.Models;
using TqkRequestLab.Automation.Scripting;
using TqkRequestLab.Core.Helpers;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Protocols.Grpc;
using TqkRequestLab.Protocols.Http;
using TqkRequestLab.Protocols.Http.GraphQl;
using TqkRequestLab.Protocols.Http.Sse;
using TqkRequestLab.Protocols.Mcp;
using TqkRequestLab.Protocols.WebSocket;
using TqkRequestLab.Storage;
using TqkRequestLab.Wpf.Enums;
using TqkRequestLab.Wpf.Interfaces;
using TqkRequestLab.Wpf.Localization;
using TqkRequestLab.Wpf.Services;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// ViewModel cửa sổ chính. Sở hữu và dispose <see cref="HttpRequestExecutor"/>, <see cref="WorkspaceWatcher"/> và editor đang mở.
/// Request đang sửa được tự lưu khi chuyển sang request khác, khi gửi, khi Ctrl+S và khi đóng cửa sổ.
/// </summary>
public partial class MainViewModel : ObservableObject, IDisposable, IEditorHost
{
    private static readonly LocalizationManager _loc = LocalizationManager.Instance;

    private readonly EnvironmentOption _noEnvironment = new(null);

    private readonly IDialogService _dialogs;
    private readonly Dispatcher _dispatcher;
    private readonly HttpRequestExecutor _http = new();
    private readonly GrpcRequestExecutor _grpc = new();
    private readonly McpRequestExecutor _mcp = new();
    private readonly SseRequestExecutor _sse = new();
    private readonly GraphQlRequestExecutor _graphQl;
    private readonly GraphQlIntrospector _introspector;
    private readonly WebSocketRequestExecutor _ws = new();
    private readonly ScriptRunner _scripts = new();
    private readonly System.Net.Http.HttpClient _oauthHttp = new();
    private readonly McpWorkspaceController _mcpController;

    /// <summary>Biến do script đặt (<c>trl.variables.set</c>), sống tới khi mở workspace khác.</summary>
    private readonly Dictionary<string, string> _runtimeVariables = new();

    private OAuth2Client? _oauth;
    private WorkspaceStore? _store;
    private Workspace? _workspace;
    private WorkspaceWatcher? _watcher;
    private CancellationTokenSource? _sendCts;
    private string? _lastRequestPath;
    private bool _resolvingConflict;
    private int _workspaceGeneration;
    private string? _pendingConflictPath;

    public MainViewModel(IDialogService dialogs, Dispatcher dispatcher, SettingsViewModel settings)
    {
        _dialogs = dialogs;
        _dispatcher = dispatcher;
        Settings = settings;
        _graphQl = new GraphQlRequestExecutor(_http);
        _introspector = new GraphQlIntrospector(_graphQl);
        _statusMessage = _loc["Status.OpenWorkspace"];
        _mcpController = new McpWorkspaceController(this, dispatcher);
        Mcp = new McpServerViewModel(settings, dialogs, new McpHost.McpHostServer(
            _mcpController, new McpChangeApprover(settings.Values, dialogs, dispatcher)));
    }

    public SettingsViewModel Settings { get; }

    /// <summary>MCP server nhúng cho AI điều khiển app (tắt mặc định).</summary>
    public McpServerViewModel Mcp { get; }

    public ObservableCollection<TreeNodeViewModel> RootNodes { get; } = new();

    public ObservableCollection<EnvironmentOption> Environments { get; } = new();

    /// <summary>Log tin nhắn của lần gửi gần nhất (gRPC stream, MCP), cập nhật trực tiếp trong lúc gửi.</summary>
    public ObservableCollection<StreamMessageViewModel> StreamLog { get; } = new();

    [ObservableProperty] private EnvironmentOption? _selectedEnvironment;
    [ObservableProperty] private TreeNodeViewModel? _selectedNode;
    [ObservableProperty] private RequestEditorBase? _editor;
    [ObservableProperty] private ResponseViewModel? _response;
    [ObservableProperty] private string _title = "TqkRequestLab";
    [ObservableProperty] private string _statusMessage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelSendCommand))]
    private bool _isSending;

    public bool HasWorkspace => _workspace is not null;

    [RelayCommand]
    private void OpenFolder()
    {
        string? path = _dialogs.PickFolder(_loc["Dialog.OpenWorkspace"]);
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
            _oauth = new OAuth2Client(_oauthHttp, FileOAuth2TokenStore.ForWorkspace(store.RootPath), new ShellBrowserLauncher());
            _sendCts?.Cancel();
            _workspaceGeneration++;
            _runtimeVariables.Clear();
            _lastResults.Clear();
            _watcher = new WorkspaceWatcher(store.RootPath, store.Files);
            _watcher.Changed += paths => _dispatcher.BeginInvoke(() => OnExternalChange(paths));
            Editor = null;
            Response = null;
            Reload(null);
            Settings.SetLastWorkspace(store.RootPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError(_loc.Format("Error.OpenWorkspace", ex.Message));
        }
    }

    private void OnExternalChange(IReadOnlyList<string> paths)
    {
        if (_store is null || _resolvingConflict) return; // hộp thoại xung đột đang mở: xử lý xong sẽ nạp lại cả cây
        if (Editor is { IsDirty: true } editor && paths.Any(p => string.Equals(p, editor.Node.Path, StringComparison.OrdinalIgnoreCase)))
        {
            ResolveConflict(editor);
            return;
        }
        Reload(SelectedNode?.Path);
        StatusMessage = _loc.Format("Status.Reloaded", paths.Count);
    }

    /// <summary>
    /// Request đang sửa (chưa lưu) bị đổi/xoá trên đĩa: hỏi giữ bản của tôi (ghi đè), nạp bản trên đĩa, hoặc để sau
    /// (đóng hộp thoại: không ghi gì, lần lưu sau hỏi lại).
    /// </summary>
    /// <returns>true nếu bản đang sửa đã được ghi (chọn giữ bản của tôi).</returns>
    private bool ResolveConflict(RequestEditorBase editor)
    {
        if (_store is null) return false;
        string path = editor.Node.Path;
        _resolvingConflict = true;
        try
        {
            bool deleted = !File.Exists(path);
            string? disk = deleted ? string.Empty : ReadWithRetry(path);
            if (disk is null)
            {
                // Tiến trình khác còn giữ file: chưa so được, hỏi lại khi lưu.
                _pendingConflictPath = path;
                StatusMessage = _loc["Status.ConflictPending"];
                return false;
            }
            string mine = RenderEditor(editor);
            if (!deleted && LineDiff.Unified(disk, mine, "", "").Length == 0)
            {
                // Bản trên đĩa đã giống hệt bản đang sửa (vd pull đúng thay đổi này): không có gì để hỏi.
                _pendingConflictPath = null;
                editor.IsDirty = false;
                Reload(path);
                return false;
            }
            string diff = LineDiff.Unified(disk, mine, _loc["Conflict.DiskLabel"], _loc["Conflict.MineLabel"]);
            switch (_dialogs.ResolveConflict(new ConflictViewModel(Path.GetFileName(path), diff, deleted)))
            {
                case ConflictChoice.LoadDisk:
                    _pendingConflictPath = null;
                    editor.IsDirty = false;
                    Reload(deleted ? null : path);
                    StatusMessage = _loc["Status.ConflictLoadedDisk"];
                    return false;
                case ConflictChoice.KeepMine:
                    _pendingConflictPath = null;
                    if (!WriteEditor(editor)) return false;
                    Reload(path);
                    StatusMessage = _loc["Status.ConflictKeptMine"];
                    return true;
                default:
                    _pendingConflictPath = path;
                    StatusMessage = _loc["Status.ConflictPending"];
                    return false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _pendingConflictPath = path;
            StatusMessage = _loc["Status.ConflictPending"];
            return false;
        }
        finally
        {
            _resolvingConflict = false;
        }
    }

    private static string? ReadWithRetry(string path)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(50);
            }
            catch (IOException)
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>YAML của bản đang sửa, dựng trên bản sao model để chưa đụng model thật trước khi người dùng quyết định.</summary>
    private string RenderEditor(RequestEditorBase editor)
    {
        WorkspaceRequest entry = editor.Node.Request;
        RequestItem original = entry.Request;
        bool dirty = editor.IsDirty;
        entry.Request = original.Clone();
        try
        {
            editor.ApplyToModel();
            return _store!.RenderRequest(entry);
        }
        finally
        {
            entry.Request = original;
            editor.IsDirty = dirty;
        }
    }

    [RelayCommand]
    private void OpenEnvironments()
    {
        if (_store is null || _workspace is null) return;
        SaveCurrent();
        EnvironmentEditorViewModel editor = new(_store, _workspace, _dialogs);
        _dialogs.ShowEnvironments(editor);
        if (!editor.HasSaved) return;
        Reload(SelectedNode?.Path);
        StatusMessage = _loc["Env.Saved"];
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
        RequestEditorBase? keepEditor = editingPath is not null ? Editor : null;

        _workspace = _store.Load();
        // Request/folder đã bị xoá (từ giao diện, MCP hay bên ngoài): bỏ kết quả gửi gần nhất của chúng.
        foreach (string gone in _lastResults.Keys.Where(p => !File.Exists(p)).ToList()) _lastResults.Remove(gone);
        Title = $"{_workspace.Settings.Name} - TqkRequestLab";

        Environments.Clear();
        Environments.Add(_noEnvironment);
        foreach (EnvironmentSettings env in _workspace.Environments) Environments.Add(new EnvironmentOption(env));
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
            ? _loc.Format("Status.Loaded", _workspace.EnumerateRequests().Count())
            : _loc.Format("Status.LoadedWithErrors", _store.LoadErrors.Count, _store.LoadErrors[0]);
        OnPropertyChanged(nameof(HasWorkspace));
    }

    partial void OnSelectedNodeChanged(TreeNodeViewModel? oldValue, TreeNodeViewModel? newValue)
    {
        if (newValue is RequestNodeViewModel req)
        {
            if (Editor?.Node == req) return;
            SaveCurrent();
            // Nạp lại cây (vd sau thay đổi bên ngoài) chọn lại đúng file cũ thì giữ response đang xem.
            bool sameRequest = string.Equals(_lastRequestPath, req.Path, StringComparison.OrdinalIgnoreCase);
            Editor = CreateEditor(req);
            if (!sameRequest)
            {
                Response = null;
                StreamLog.Clear();
            }
            _lastRequestPath = req.Path;
        }
    }

    private RequestEditorBase? CreateEditor(RequestNodeViewModel node) => node.Request.Request switch
    {
        HttpRequestItem => new RequestEditorViewModel(node),
        GrpcRequestItem => new GrpcRequestEditorViewModel(node, this, _grpc),
        McpRequestItem => new McpRequestEditorViewModel(node, this),
        SseRequestItem => new SseRequestEditorViewModel(node),
        GraphQlRequestItem => new GraphQlRequestEditorViewModel(node, this, _introspector),
        WebSocketRequestItem => new WebSocketRequestEditorViewModel(node, this),
        _ => null,
    };

    partial void OnEditorChanged(RequestEditorBase? oldValue, RequestEditorBase? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue))
        {
            // Lượt gửi đang dùng kết nối MCP của editor cũ: huỷ trước khi editor dispose kết nối đó.
            if (IsSending && oldValue is McpRequestEditorViewModel { Connection: not null }) _sendCts?.Cancel();
            oldValue?.Dispose();
        }
        SendCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsSendingChanged(bool value)
    {
        if (Editor is McpRequestEditorViewModel mcp)
        {
            mcp.ConnectCommand.NotifyCanExecuteChanged();
            mcp.DisconnectCommand.NotifyCanExecuteChanged();
        }
    }

    RequestExecutionContext IEditorHost.BuildContext(RequestItem draft, WorkspaceFolder folder)
        => new RequestContextBuilder(_workspace ?? throw new InvalidOperationException("No workspace."))
            .Build(draft, folder, SelectedEnvironment?.Settings);

    string? IEditorHost.WorkspaceRoot => _workspace?.RootPath;

    [RelayCommand]
    private void Save()
    {
        if (SaveCurrent()) StatusMessage = _loc["Status.Saved"];
    }

    /// <returns>true nếu có lưu.</returns>
    public bool SaveCurrent()
    {
        if (_store is null || Editor is not { IsDirty: true } editor) return false;
        // Xung đột chưa giải (đóng hộp thoại/đọc file lỗi): hỏi lại thay vì ghi đè lặng lẽ.
        if (string.Equals(_pendingConflictPath, editor.Node.Path, StringComparison.OrdinalIgnoreCase)) return ResolveConflict(editor);
        return WriteEditor(editor);
    }

    private bool WriteEditor(RequestEditorBase editor)
    {
        if (_store is null) return false;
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
            _dialogs.ShowError(_loc.Format("Error.Save", ex.Message));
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

        RequestEditorBase editor = Editor;
        if (editor is WebSocketRequestEditorViewModel ws)
        {
            // WebSocket giữ kết nối trong editor; Send (Ctrl+Enter) là gửi tin đang soạn, log nằm ngay trong editor.
            await ws.SendMessageAsync();
            return;
        }
        StreamLog.Clear();
        RequestExecutionContext context = new RequestContextBuilder(_workspace)
            .Build(editor.RequestModel, editor.Node.Request.Parent, SelectedEnvironment?.Settings) with
            {
                OnMessage = m => _dispatcher.BeginInvoke(() => StreamLog.Add(new StreamMessageViewModel(m))),
            };

        _sendCts = new CancellationTokenSource();
        IsSending = true;
        StatusMessage = _loc["Status.Sending"];
        try
        {
            Func<RequestExecutionContext, CancellationToken, Task<RequestResult>>? send = editor is McpRequestEditorViewModel { Connection: not null } mcp
                ? (c, ct) => SendMcpAsync(mcp, c, ct)
                : null;
            RequestRunResult run = await RunPipelineAsync(context, send, _sendCts.Token);
            _lastResults[editor.Node.Path] = run;
            RequestResult result = run.Result;
            Response = new ResponseViewModel(run);
            StatusMessage = result.Error ?? $"{Response.StatusText} in {Response.TimeText}";
            if (run.Tests.Count > 0) StatusMessage += _loc.Format("Status.Tests", run.Tests.Count(t => t.Passed), run.Tests.Count);
            string? url = editor.RequestModel switch
            {
                HttpRequestItem h => h.Url,
                GrpcRequestItem g => g.Url,
                McpRequestItem m => m.Url,
                SseRequestItem s => s.Url,
                GraphQlRequestItem q => q.Url,
                _ => null,
            };
            if (context.Variables is VariableResolver resolver && resolver.FindUnresolved(url) is { Count: > 0 } missing)
                StatusMessage += _loc.Format("Status.Unresolved", string.Join(", ", missing));
        }
        catch (OperationCanceledException)
        {
            StatusMessage = _loc["Status.Cancelled"];
        }
        finally
        {
            IsSending = false;
            _sendCts.Dispose();
            _sendCts = null;
        }
    }

    /// <summary>Dùng lại kết nối sống nếu cấu hình còn khớp lúc kết nối; không thì báo trong log và gửi bằng kết nối tạm.</summary>
    private async Task<RequestResult> SendMcpAsync(McpRequestEditorViewModel editor, RequestExecutionContext context, CancellationToken cancellationToken)
    {
        McpConnection? live = editor.GetConnectionFor(McpConnection.Resolve(context));
        if (live is null)
            StreamLog.Add(new StreamMessageViewModel(new StreamMessage(TimeSpan.Zero, Core.Enums.StreamDirection.Info, _loc["Mcp.SettingsChanged"])));
        return await _mcp.ExecuteAsync(context, live, cancellationToken);
    }

    /// <summary>
    /// Chạy pipeline với bản sao biến runtime: script chạy trên thread pool nên đưa bản sao, chép lại trên UI thread
    /// chỉ các khoá lần chạy này đã đổi/xoá (lần gửi khác chạy chồng — giao diện + MCP — không bị ghi đè hết);
    /// mở workspace khác giữa chừng thì bỏ. Dùng chung cho Send và gửi từ MCP.
    /// </summary>
    private async Task<RequestRunResult> RunPipelineAsync(RequestExecutionContext context,
        Func<RequestExecutionContext, CancellationToken, Task<RequestResult>>? send, CancellationToken cancellationToken)
    {
        int generation = _workspaceGeneration;
        Dictionary<string, string> start = new(_runtimeVariables);
        Dictionary<string, string> runtime = new(start);
        RequestRunResult run = await CreatePipeline().RunAsync(context, runtime, send, cancellationToken);
        if (generation == _workspaceGeneration) RuntimeVariableMerge.Apply(start, runtime, _runtimeVariables);
        return run;
    }

    private bool CanCancelSend() => IsSending;

    [RelayCommand(CanExecute = nameof(CanCancelSend))]
    private void CancelSend() => _sendCts?.Cancel();

    private IRequestExecutor GetExecutor(RequestItem request) => request switch
    {
        GrpcRequestItem => _grpc,
        McpRequestItem => _mcp,
        SseRequestItem => _sse,
        GraphQlRequestItem => _graphQl,
        WebSocketRequestItem => _ws,
        _ => _http,
    };

    /// <summary>Script → OAuth2 → executor → test, dùng chung cho Send và cửa sổ chạy collection.</summary>
    private RequestPipeline CreatePipeline()
        => new(GetExecutor, _scripts, _oauth is null ? null : new OAuth2RequestAuthorizer(_oauth));

    async Task IEditorHost.AuthorizeAsync(RequestExecutionContext context, CancellationToken cancellationToken)
    {
        if (_oauth is not null) await new OAuth2RequestAuthorizer(_oauth).AuthorizeAsync(context, cancellationToken);
    }

    /// <summary>Auth OAuth2 hiệu lực (đã gộp kế thừa folder) của request đang sửa; null nếu không dùng OAuth2.</summary>
    private (AuthSettings Auth, RequestExecutionContext Context, HttpAuthEditorBase Editor)? CurrentOAuth()
    {
        if (_workspace is null || Editor is not HttpAuthEditorBase editor) return null;
        bool dirty = editor.IsDirty;
        editor.ApplyToModel();
        editor.IsDirty = dirty;
        RequestExecutionContext context = new RequestContextBuilder(_workspace).Build(editor.RequestModel, editor.Node.Request.Parent, SelectedEnvironment?.Settings);
        AuthSettings? auth = RequestAuthHelper.GetAuth(context.Request);
        return auth is { Type: Core.Enums.AuthType.OAuth2 } ? (auth, context, editor) : null;
    }

    /// <summary>Đang chờ lấy token (có thể đang chờ đăng nhập trong trình duyệt): chặn bấm lại Get/Clear token.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GetOAuthTokenCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearOAuthTokenCommand))]
    private bool _isFetchingToken;

    private bool CanUseOAuthToken() => !IsFetchingToken;

    [RelayCommand(CanExecute = nameof(CanUseOAuthToken))]
    private async Task GetOAuthTokenAsync()
    {
        if (_oauth is null || IsFetchingToken || CurrentOAuth() is not { } current) return;
        IsFetchingToken = true;
        current.Editor.OAuthStatus = _loc["Auth.TokenFetching"];
        try
        {
            OAuth2Token token = await _oauth.GetTokenAsync(current.Auth, current.Context.Variables, forceNew: true);
            current.Editor.OAuthStatus = DescribeToken(token);
        }
        catch (OAuth2Exception ex)
        {
            current.Editor.OAuthStatus = _loc.Format("Auth.TokenFailed", ex.Message);
        }
        finally
        {
            IsFetchingToken = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseOAuthToken))]
    private void ClearOAuthToken()
    {
        if (_oauth is null || CurrentOAuth() is not { } current) return;
        try
        {
            _oauth.ClearToken(current.Auth, current.Context.Variables);
            current.Editor.OAuthStatus = _loc["Auth.TokenCleared"];
        }
        catch (OAuth2Exception ex)
        {
            current.Editor.OAuthStatus = _loc.Format("Auth.TokenFailed", ex.Message);
        }
    }

    private static string DescribeToken(OAuth2Token token) => token.ExpiresAt is { } at
        ? _loc.Format("Auth.TokenExpires", at.ToLocalTime().ToString("g"))
        : _loc["Auth.TokenNoExpiry"];

    [RelayCommand]
    private void RunFolder()
    {
        if (_workspace is null || TargetFolder is not { } folder) return;
        SaveCurrent();
        _dialogs.ShowRunner(new RunnerViewModel(_workspace, folder, SelectedEnvironment?.Settings, CreatePipeline()));
    }

    [RelayCommand]
    private void OpenMcpServer() => _dialogs.ShowMcpServer(Mcp);

    [RelayCommand]
    private void OpenGit()
    {
        if (_workspace is null) return;
        SaveCurrent();
        _dialogs.ShowGit(new GitViewModel(_workspace.RootPath));
    }

    /// <summary>Folder đích khi tạo mới: folder đang chọn, folder chứa request đang chọn, hoặc gốc.</summary>
    private WorkspaceFolder? TargetFolder => SelectedNode switch
    {
        FolderNodeViewModel f => f.Folder,
        RequestNodeViewModel r => r.Request.Parent,
        _ => _workspace?.Requests,
    };

    [RelayCommand]
    private void NewRequest() => CreateNew(_loc["Dialog.NewRequest"], name => new HttpRequestItem { Name = name });

    [RelayCommand]
    private void NewGrpcRequest() => CreateNew(_loc["Dialog.NewGrpcRequest"], name => new GrpcRequestItem { Name = name, Url = "http://localhost:5000" });

    [RelayCommand]
    private void NewWebSocketRequest() => CreateNew(_loc["Dialog.NewWebSocketRequest"], name => new WebSocketRequestItem { Name = name, Url = "ws://localhost:5000/ws" });

    [RelayCommand]
    private void NewSseRequest() => CreateNew(_loc["Dialog.NewSseRequest"], name => new SseRequestItem { Name = name });

    [RelayCommand]
    private void NewGraphQlRequest() => CreateNew(_loc["Dialog.NewGraphQlRequest"], name => new GraphQlRequestItem
    {
        Name = name,
        Url = "http://localhost:5000/graphql",
        Query = "query {\n  __typename\n}\n",
    });

    [RelayCommand]
    private void NewMcpRequest() => CreateNew(_loc["Dialog.NewMcpRequest"], name => new McpRequestItem { Name = name });

    /// <summary>Đứng ở gốc thì request gRPC/MCP vào <c>grpc/</c>/<c>mcp/</c> như kế hoạch mục 4; đứng trong folder thì vào folder đó.</summary>
    private void CreateNew(string title, Func<string, RequestItem> factory)
    {
        if (_store is null || _workspace is null || TargetFolder is not { } folder) return;
        string? name = _dialogs.Prompt(title, _loc["Dialog.NewRequestName"], title);
        if (string.IsNullOrWhiteSpace(name)) return;
        SaveCurrent();
        RequestItem request = factory(name.Trim());
        if (folder == _workspace.Requests) folder = _store.GetDefaultFolder(_workspace, request.Kind);
        try
        {
            WorkspaceRequest created = _store.CreateRequest(folder, request);
            Reload(created.FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError(_loc.Format("Error.Save", ex.Message));
        }
    }

    [RelayCommand]
    private void NewFolder()
    {
        if (_store is null || TargetFolder is not { } parent) return;
        string? name = _dialogs.Prompt(_loc["Dialog.NewFolder"], _loc["Dialog.NewFolderName"], _loc["Dialog.NewFolder"]);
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

    /// <summary>Thời gian tối đa chờ editor đóng kết nối lúc thoát app.</summary>
    public static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    public void Dispose()
    {
        // Dừng MCP trước để AI không gọi vào lúc đang dọn: chặn lời gọi mới/đang xếp hàng rồi mới tắt server.
        _mcpController.Close();
        Mcp.Dispose();
        _watcher?.Dispose();
        _sendCts?.Cancel();
        if (Editor is { } editor)
        {
            // Đóng cửa sổ là đường đồng bộ (Closing không chờ được async): chờ có hạn việc đóng kết nối (WebSocket Close, tiến trình MCP).
            // Chạy trên thread pool để continuation không cần UI thread đang bị chặn ở đây.
            try { Task.Run(editor.ShutdownAsync).Wait(ShutdownTimeout); }
            catch (AggregateException) { }
        }
        _http.Dispose();
        _sse.Dispose();
        _oauthHttp.Dispose();
    }
}
