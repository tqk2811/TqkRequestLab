using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Protocols.WebSocket;
using TqkRequestLab.Wpf.Interfaces;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Bản sửa của request WebSocket, giữ một <see cref="WebSocketSession"/> sống trong editor: kết nối, gửi nhiều tin, xem log có thời gian.
/// Sở hữu session: đóng đúng cách khi ngắt, khi đổi request (<see cref="Dispose"/>) hoặc khi đóng cửa sổ (<see cref="ShutdownAsync"/>).
/// Đổi url/header/auth khi đang kết nối chỉ có tác dụng ở lần kết nối sau.
/// </summary>
public partial class WebSocketRequestEditorViewModel : HttpAuthEditorBase
{
    private static readonly LocalizationManager _loc = LocalizationManager.Instance;

    public static IReadOnlyList<WebSocketPayloadType> PayloadTypes { get; } = Enum.GetValues<WebSocketPayloadType>();

    private readonly IEditorHost _host;
    private readonly SynchronizationContext? _ui;
    private CancellationTokenSource? _connectCts;
    private WebSocketSession? _session;
    private Task _closing = Task.CompletedTask;

    public WebSocketRequestEditorViewModel(RequestNodeViewModel node, IEditorHost host)
        : base(node)
    {
        _host = host;
        _ui = SynchronizationContext.Current;
        LoadFromModel();
    }

    public WebSocketRequestItem Model => (WebSocketRequestItem)RequestModel;

    /// <summary>Log gửi/nhận của các kết nối trong editor này (xoá bằng <see cref="ClearLogCommand"/>).</summary>
    public ObservableCollection<StreamMessageViewModel> Log { get; } = new();

    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private string _subprotocolsText = string.Empty;
    [ObservableProperty] private WebSocketPayloadType _messageType;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _connectionStatus = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    [NotifyCanExecuteChangedFor(nameof(DisconnectCommand))]
    [NotifyCanExecuteChangedFor(nameof(SendMessageCommand))]
    private bool _isBusy;

    public bool IsConnected => _session is { IsOpen: true };

    protected override bool IsTransientProperty(string? name) => base.IsTransientProperty(name)
        || name is nameof(ConnectionStatus) or nameof(IsBusy) or nameof(IsConnected);

    protected override void LoadCore()
    {
        WebSocketRequestItem m = Model;
        Url = m.Url;
        SubprotocolsText = string.Join(", ", m.Subprotocols);
        MessageType = m.MessageType;
        Message = m.Message;
        LoadHeadersAndAuth(m.Headers, m.Auth);
    }

    protected override void ApplyCore() => WriteTo(Model);

    private void WriteTo(WebSocketRequestItem m)
    {
        m.Url = Url.Trim();
        m.Subprotocols = SubprotocolsText.Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        m.MessageType = MessageType;
        m.Message = Message;
        m.Auth = ReadAuth();
        m.Headers = ReadRows(Headers);
    }

    private bool CanConnect() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        await DisconnectCoreAsync();
        WebSocketRequestItem draft = (WebSocketRequestItem)Model.Clone();
        WriteTo(draft);
        RequestExecutionContext context = _host.BuildContext(draft, Node.Request.Parent);
        IsBusy = true;
        try
        {
            // Đăng nhập OAuth2 trong trình duyệt có thể lâu hơn hạn kết nối, nên lấy token trước khi đếm giờ.
            await _host.AuthorizeAsync(context, CancellationToken.None);
        }
        catch (Automation.OAuth2.OAuth2Exception ex)
        {
            ConnectionStatus = _loc.Format("Ws.ConnectFailed", "OAuth2: " + ex.Message);
            IsBusy = false;
            return;
        }
        _connectCts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        ConnectionStatus = _loc["Ws.Connecting"];
        try
        {
            WebSocketSession session = await WebSocketSession.ConnectAsync((WebSocketRequestItem)context.Request, context.Variables, OnLog, _connectCts.Token);
            _session = session;
            // Theo dõi Completion thay vì sự kiện Closed: server đóng ngay sau bắt tay thì Closed đã phát trước khi kịp đăng ký,
            // còn continuation của task đã xong vẫn chạy.
            _ = session.Completion.ContinueWith(_ => Post(() => OnSessionClosed(session)), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            ConnectionStatus = string.IsNullOrEmpty(session.SubProtocol)
                ? _loc.Format("Ws.Connected", session.Url)
                : _loc.Format("Ws.ConnectedWithProtocol", session.Url, session.SubProtocol);
        }
        catch (WebSocketConnectException ex)
        {
            ConnectionStatus = _loc.Format("Ws.ConnectFailed", ex.Message);
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(IsConnected));
            SendMessageCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanDisconnect() => !IsBusy && IsConnected;

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task DisconnectAsync()
    {
        IsBusy = true;
        try
        {
            await DisconnectCoreAsync();
        }
        finally
        {
            IsBusy = false;
        }
        ConnectionStatus = _loc["Ws.Disconnected"];
    }

    private bool CanSendMessage() => !IsBusy;

    /// <summary>Gửi tin đang soạn; chưa kết nối thì kết nối trước. Biến <c>{{tên}}</c> trong tin được thay theo environment đang chọn.</summary>
    [RelayCommand(CanExecute = nameof(CanSendMessage))]
    public async Task SendMessageAsync()
    {
        if (!IsConnected) await ConnectAsync();
        if (_session is not { } session || !session.IsOpen) return;
        WebSocketRequestItem draft = (WebSocketRequestItem)Model.Clone();
        WriteTo(draft);
        string text = _host.BuildContext(draft, Node.Request.Parent).Variables.Resolve(Message);
        try
        {
            await session.SendAsync(MessageType, text, CancellationToken.None);
        }
        catch (FormatException)
        {
            ConnectionStatus = _loc["Ws.InvalidBase64"];
        }
        catch (InvalidOperationException ex)
        {
            ConnectionStatus = _loc.Format("Ws.SendFailed", ex.Message);
        }
    }

    [RelayCommand]
    private void ClearLog() => Log.Clear();

    private void OnLog(StreamMessage message) => Post(() => Log.Add(new StreamMessageViewModel(message)));

    private void OnSessionClosed(WebSocketSession session)
    {
        if (!ReferenceEquals(_session, session)) return;
        _session = null;
        _closing = session.DisposeAsync().AsTask();
        ConnectionStatus = _loc["Ws.Closed"];
        OnPropertyChanged(nameof(IsConnected));
        DisconnectCommand.NotifyCanExecuteChanged();
    }

    private void Post(Action action)
    {
        if (_ui is null) action();
        else _ui.Post(_ => action(), null);
    }

    private async Task DisconnectCoreAsync()
    {
        _connectCts?.Cancel();
        _connectCts = null;
        WebSocketSession? s = _session;
        _session = null;
        OnPropertyChanged(nameof(IsConnected));
        DisconnectCommand.NotifyCanExecuteChanged();
        if (s is not null) await s.DisposeAsync();
        await _closing;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsConnected)) DisconnectCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Đóng kết nối nền (bắt tay Close có hạn <see cref="WebSocketSession.CloseTimeout"/>), không chặn UI.</summary>
    public override void Dispose() => _closing = ShutdownAsync();

    public override Task ShutdownAsync()
    {
        _connectCts?.Cancel();
        WebSocketSession? s = _session;
        _session = null;
        Task previous = _closing;
        return s is null ? previous : Task.WhenAll(previous, s.DisposeAsync().AsTask());
    }
}
