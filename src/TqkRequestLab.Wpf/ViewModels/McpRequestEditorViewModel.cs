using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ModelContextProtocol;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Protocols.Mcp;
using TqkRequestLab.Protocols.Mcp.Models;
using TqkRequestLab.Wpf.Interfaces;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Bản sửa của request MCP. Ngoài cấu hình kết nối và thao tác, editor có thể mở một <see cref="McpConnection"/> sống
/// để liệt kê tools/resources/prompts; chọn một mục thì đặt sẵn thao tác/đích và dựng form đối số từ JSON Schema.
/// Sở hữu kết nối đó: dispose khi ngắt, khi đổi request (<see cref="Dispose"/>) hoặc khi đóng cửa sổ.
/// </summary>
public partial class McpRequestEditorViewModel : RequestEditorBase
{
    private static readonly LocalizationManager _loc = LocalizationManager.Instance;
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static IReadOnlyList<McpTransportType> Transports { get; } = Enum.GetValues<McpTransportType>();
    public static IReadOnlyList<McpOperation> Operations { get; } = Enum.GetValues<McpOperation>();

    private readonly IEditorHost _host;
    private CancellationTokenSource? _connectCts;
    private bool _syncingForm;

    public McpRequestEditorViewModel(RequestNodeViewModel node, IEditorHost host)
        : base(node)
    {
        _host = host;
        TrackRows(EnvironmentVariables);
        TrackRows(Headers);
        Fields.CollectionChanged += (_, e) =>
        {
            if (e.NewItems is not null)
                foreach (ArgumentFieldViewModel f in e.NewItems) f.PropertyChanged += OnFieldChanged;
        };
        LoadFromModel();
    }

    public McpRequestItem Model => (McpRequestItem)RequestModel;

    public ObservableCollection<KeyValueRowViewModel> EnvironmentVariables { get; } = new();

    public ObservableCollection<KeyValueRowViewModel> Headers { get; } = new();

    public ObservableCollection<McpToolInfo> Tools { get; } = new();

    public ObservableCollection<McpResourceInfo> Resources { get; } = new();

    public ObservableCollection<McpPromptInfo> Prompts { get; } = new();

    public ObservableCollection<ArgumentFieldViewModel> Fields { get; } = new();

    /// <summary>Kết nối đang mở (nếu có) để Send dùng lại thay vì mở tiến trình/phiên mới.</summary>
    public McpConnection? Connection { get; private set; }

    /// <summary><see cref="McpConnection.ConnectionKey"/> của cấu hình lúc mở <see cref="Connection"/>.</summary>
    private string? _connectionKey;

    /// <summary>
    /// Kết nối sống dùng được cho request đã thay biến <paramref name="resolved"/>; null nếu chưa kết nối hoặc cấu hình/environment
    /// đã đổi từ lúc kết nối (khi đó Send mở kết nối tạm theo cấu hình mới).
    /// </summary>
    public McpConnection? GetConnectionFor(McpRequestItem resolved)
        => Connection is not null && McpConnection.ConnectionKey(resolved) == _connectionKey ? Connection : null;

    [ObservableProperty] private McpTransportType _transport;
    [ObservableProperty] private string _command = string.Empty;
    [ObservableProperty] private string _argumentsText = string.Empty;
    [ObservableProperty] private string _workingDirectory = string.Empty;
    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private McpOperation _operation;
    [ObservableProperty] private string _target = string.Empty;
    [ObservableProperty] private string _argumentsJson = "{}";

    [ObservableProperty] private bool _isRawJson = true;
    [ObservableProperty] private string _connectionStatus = string.Empty;
    [ObservableProperty] private McpToolInfo? _selectedTool;
    [ObservableProperty] private McpResourceInfo? _selectedResource;
    [ObservableProperty] private McpPromptInfo? _selectedPrompt;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    [NotifyCanExecuteChangedFor(nameof(DisconnectCommand))]
    private bool _isConnecting;

    public bool IsStdio => Transport == McpTransportType.Stdio;

    public bool IsHttp => Transport == McpTransportType.Http;

    public bool IsConnected => Connection is not null;

    public bool HasArguments => Operation is McpOperation.CallTool or McpOperation.GetPrompt;

    public bool HasTarget => Operation is McpOperation.CallTool or McpOperation.GetPrompt or McpOperation.ReadResource;

    public bool HasFields => Fields.Count > 0;

    protected override bool IsTransientProperty(string? name) => name is nameof(IsRawJson) or nameof(ConnectionStatus)
        or nameof(SelectedTool) or nameof(SelectedResource) or nameof(SelectedPrompt) or nameof(IsConnecting) or nameof(IsStdio)
        or nameof(IsHttp) or nameof(IsConnected) or nameof(HasArguments) or nameof(HasTarget) or nameof(HasFields);

    protected override void LoadCore()
    {
        McpRequestItem m = Model;
        Transport = m.Transport;
        Command = m.Command;
        ArgumentsText = string.Join(Environment.NewLine, m.Arguments);
        WorkingDirectory = m.WorkingDirectory ?? string.Empty;
        Url = m.Url;
        Operation = m.Operation;
        Target = m.Target;
        ArgumentsJson = m.ArgumentsJson;
        FillRows(EnvironmentVariables, m.EnvironmentVariables);
        FillRows(Headers, m.Headers);
    }

    protected override void ApplyCore() => WriteTo(Model);

    private void WriteTo(McpRequestItem m)
    {
        m.Transport = Transport;
        m.Command = Command.Trim();
        m.Arguments = ArgumentsText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(a => a.Trim()).Where(a => a.Length > 0).ToList();
        m.WorkingDirectory = string.IsNullOrWhiteSpace(WorkingDirectory) ? null : WorkingDirectory.Trim();
        m.Url = Url.Trim();
        m.Operation = Operation;
        m.Target = Target.Trim();
        m.ArgumentsJson = string.IsNullOrWhiteSpace(ArgumentsJson) ? "{}" : ArgumentsJson;
        m.EnvironmentVariables = ReadRows(EnvironmentVariables);
        m.Headers = ReadRows(Headers);
    }

    /// <summary>Không kết nối lại/ngắt khi Send đang chạy: lượt gửi có thể đang dùng kết nối hiện tại.</summary>
    private bool CanConnect() => !IsConnecting && !_host.IsSending;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        await DisconnectCoreAsync();
        McpRequestItem draft = (McpRequestItem)Model.Clone();
        WriteTo(draft);
        RequestExecutionContext context = _host.BuildContext(draft, Node.Request.Parent);
        McpRequestItem resolved = McpConnection.Resolve(context);

        _connectCts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        IsConnecting = true;
        ConnectionStatus = _loc["Mcp.Connecting"];
        try
        {
            McpConnection connection = await McpConnection.ConnectAsync(resolved, _host.WorkspaceRoot, null, _connectCts.Token);
            Connection = connection;
            _connectionKey = McpConnection.ConnectionKey(resolved);
            OnPropertyChanged(nameof(IsConnected));
            IReadOnlyList<McpToolInfo> tools = connection.SupportsTools ? await connection.ListToolsAsync(_connectCts.Token) : [];
            IReadOnlyList<McpResourceInfo> resources = await connection.ListResourcesAsync(_connectCts.Token);
            IReadOnlyList<McpPromptInfo> prompts = await connection.ListPromptsAsync(_connectCts.Token);
            Replace(Tools, tools);
            Replace(Resources, resources);
            Replace(Prompts, prompts);
            ConnectionStatus = _loc.Format("Mcp.Connected", $"{connection.ServerName} {connection.ServerVersion}".Trim(), tools.Count, resources.Count, prompts.Count);
            RestoreSelection();
        }
        catch (Exception ex) when (ex is McpException or IOException or HttpRequestException or ArgumentException or InvalidOperationException
                                       or OperationCanceledException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            await DisconnectCoreAsync();
            ConnectionStatus = _loc.Format("Mcp.ConnectFailed", ex.Message);
        }
        finally
        {
            IsConnecting = false;
        }
    }

    private bool CanDisconnect() => !IsConnecting && !_host.IsSending;

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task DisconnectAsync()
    {
        await DisconnectCoreAsync();
        ConnectionStatus = _loc["Mcp.Disconnected"];
    }

    private async Task DisconnectCoreAsync()
    {
        _connectCts?.Dispose();
        _connectCts = null;
        McpConnection? c = Connection;
        Connection = null;
        OnPropertyChanged(nameof(IsConnected));
        Tools.Clear();
        Resources.Clear();
        Prompts.Clear();
        if (c is not null)
        {
            try { await c.DisposeAsync(); }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException) { }
        }
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (T item in items) target.Add(item);
    }

    /// <summary>Sau khi kết nối, chọn lại mục ứng với thao tác/đích đang lưu để có form đối số.</summary>
    private void RestoreSelection()
    {
        switch (Operation)
        {
            case McpOperation.CallTool:
                BuildToolFields(Tools.FirstOrDefault(t => t.Name == Target));
                break;
            case McpOperation.GetPrompt:
                BuildPromptFields(Prompts.FirstOrDefault(p => p.Name == Target));
                break;
        }
    }

    partial void OnSelectedToolChanged(McpToolInfo? value)
    {
        if (value is null) return;
        Operation = McpOperation.CallTool;
        Target = value.Name;
        BuildToolFields(value);
    }

    partial void OnSelectedResourceChanged(McpResourceInfo? value)
    {
        if (value is null) return;
        Operation = McpOperation.ReadResource;
        Target = value.Uri;
        Fields.Clear();
        OnPropertyChanged(nameof(HasFields));
    }

    partial void OnSelectedPromptChanged(McpPromptInfo? value)
    {
        if (value is null) return;
        Operation = McpOperation.GetPrompt;
        Target = value.Name;
        BuildPromptFields(value);
    }

    private void BuildToolFields(McpToolInfo? tool)
    {
        Fields.Clear();
        if (tool is not null && tool.InputSchema.ValueKind == JsonValueKind.Object
            && tool.InputSchema.TryGetProperty("properties", out JsonElement props) && props.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> required = tool.InputSchema.TryGetProperty("required", out JsonElement req) && req.ValueKind == JsonValueKind.Array
                ? req.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToHashSet()
                : [];
            foreach (JsonProperty p in props.EnumerateObject())
            {
                string type = p.Value.TryGetProperty("type", out JsonElement t)
                    ? t.ValueKind == JsonValueKind.String ? t.GetString()! : t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().FirstOrDefault(x => x.GetString() != "null").GetString() ?? "string" : "string"
                    : "string";
                string? description = p.Value.TryGetProperty("description", out JsonElement d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                Fields.Add(new ArgumentFieldViewModel(p.Name, type, description, required.Contains(p.Name)));
            }
        }
        AfterFieldsBuilt();
    }

    private void BuildPromptFields(McpPromptInfo? prompt)
    {
        Fields.Clear();
        if (prompt is not null)
            foreach (McpPromptArgumentInfo a in prompt.Arguments)
                Fields.Add(new ArgumentFieldViewModel(a.Name, "string", a.Description, a.Required));
        AfterFieldsBuilt();
    }

    private void AfterFieldsBuilt()
    {
        OnPropertyChanged(nameof(HasFields));
        LoadFieldsFromJson();
        IsRawJson = Fields.Count == 0;
        if (Fields.Count > 0) WriteFieldsToJson();
    }

    private void LoadFieldsFromJson()
    {
        _syncingForm = true;
        try
        {
            JsonObject? obj = null;
            try { obj = JsonNode.Parse(string.IsNullOrWhiteSpace(ArgumentsJson) ? "{}" : ArgumentsJson) as JsonObject; }
            catch (JsonException) { }
            foreach (ArgumentFieldViewModel f in Fields)
                f.SetFromJson(obj is not null && obj.TryGetPropertyValue(f.Name, out JsonNode? n) ? n : null);
        }
        finally
        {
            _syncingForm = false;
        }
    }

    private void WriteFieldsToJson()
    {
        JsonObject obj = new();
        foreach (ArgumentFieldViewModel f in Fields)
        {
            JsonNode? node = f.ToJson(out bool include);
            if (include) obj[f.Name] = node;
        }
        // Cùng nội dung chỉ khác định dạng thì giữ nguyên chữ người dùng, tránh bật "chưa lưu" chỉ vì chọn tool.
        try
        {
            if (JsonNode.DeepEquals(JsonNode.Parse(string.IsNullOrWhiteSpace(ArgumentsJson) ? "{}" : ArgumentsJson), obj)) return;
        }
        catch (JsonException) { }
        _syncingForm = true;
        try { ArgumentsJson = obj.ToJsonString(_indented); }
        finally { _syncingForm = false; }
    }

    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_syncingForm) WriteFieldsToJson();
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(Transport):
                OnPropertyChanged(nameof(IsStdio));
                OnPropertyChanged(nameof(IsHttp));
                break;
            case nameof(Operation):
                OnPropertyChanged(nameof(HasArguments));
                OnPropertyChanged(nameof(HasTarget));
                break;
            case nameof(IsRawJson) when !IsRawJson:
                LoadFieldsFromJson();
                break;
        }
    }

    /// <summary>Ngắt kết nối nền: dispose có thể chờ tiến trình stdio thoát, không chặn UI.</summary>
    public override void Dispose() => _ = ShutdownAsync();

    /// <summary>
    /// Lúc thoát app phía gọi chờ task này có hạn; tiến trình stdio không thoát kịp thì bị Job Object của app
    /// (<see cref="Helpers.ChildProcessJob"/>) kết thúc cùng app.
    /// </summary>
    public override Task ShutdownAsync()
    {
        _connectCts?.Cancel();
        McpConnection? c = Connection;
        Connection = null;
        _connectionKey = null;
        if (c is null) return Task.CompletedTask;
        return Task.Run(async () =>
        {
            try { await c.DisposeAsync(); }
            catch (Exception) { }
        });
    }
}
