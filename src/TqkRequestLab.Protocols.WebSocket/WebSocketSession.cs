using System.Buffers;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Protocols.Http;

namespace TqkRequestLab.Protocols.WebSocket;

/// <summary>
/// Một kết nối WebSocket đang mở: vòng nhận chạy nền, mỗi tin gửi/nhận báo qua callback log kèm thời điểm tính từ lúc bắt đầu kết nối.
/// Sở hữu <see cref="ClientWebSocket"/>: <see cref="DisposeAsync"/> đóng theo bắt tay chuẩn (gửi Close, chờ server đáp) rồi mới huỷ.
/// </summary>
public sealed class WebSocketSession : IAsyncDisposable
{
    /// <summary>Thời gian chờ server đáp Close trước khi cắt ngang.</summary>
    public static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);

    private const int MaxMessageBytes = 16 * 1024 * 1024;

    private readonly ClientWebSocket _socket;
    private readonly Stopwatch _clock;
    private readonly Action<StreamMessage> _log;
    private readonly CancellationTokenSource _receiveCts = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private Task _receiveLoop = Task.CompletedTask;
    private int _disposed;

    private WebSocketSession(ClientWebSocket socket, Stopwatch clock, Action<StreamMessage> log)
    {
        _socket = socket;
        _clock = clock;
        _log = log;
    }

    /// <summary>Subprotocol server đã chọn (rỗng nếu không có).</summary>
    public string? SubProtocol => _socket.SubProtocol;

    public int? HandshakeStatusCode { get; private set; }

    public IReadOnlyList<ResponseHeader> HandshakeHeaders { get; private set; } = [];

    public string Url { get; private set; } = string.Empty;

    public bool IsOpen => _socket.State == WebSocketState.Open;

    /// <summary>Xong khi vòng nhận kết thúc (server đóng, lỗi mạng, hoặc mình đóng).</summary>
    public Task Completion => _receiveLoop;

    /// <summary>Báo khi kết nối kết thúc vì bất kỳ lý do gì; gọi trên thread nền.</summary>
    public event Action? Closed;

    /// <param name="request">Request đã gộp kế thừa; chuỗi còn biến, thay bằng <paramref name="variables"/>.</param>
    /// <param name="log">Gọi trên thread nền, không được ném lỗi.</param>
    /// <exception cref="WebSocketConnectException">Không kết nối được; có mã HTTP nếu server từ chối bắt tay.</exception>
    public static async Task<WebSocketSession> ConnectAsync(WebSocketRequestItem request, IVariableResolver variables,
        Action<StreamMessage> log, CancellationToken cancellationToken)
    {
        Stopwatch clock = Stopwatch.StartNew();
        Uri uri;
        HttpRequestMessage message;
        try
        {
            message = new HttpRequestMessageBuilder(variables).Build(new HttpRequestItem
            {
                Name = request.Name,
                Method = "GET",
                Url = NormalizeUrl(variables.Resolve(request.Url)),
                Headers = new(request.Headers),
                Auth = request.Auth.Clone(),
            });
            uri = message.RequestUri!;
        }
        catch (Exception ex) when (ex is UriFormatException or FormatException or InvalidOperationException or ArgumentException)
        {
            throw new WebSocketConnectException("Invalid request: " + ex.Message, null);
        }

        ClientWebSocket socket = new();
        socket.Options.CollectHttpResponseDetails = true;
        try
        {
            using (message)
            {
                foreach (KeyValuePair<string, IEnumerable<string>> h in message.Headers)
                    socket.Options.SetRequestHeader(h.Key, string.Join(", ", h.Value));
            }
            foreach (string p in request.Subprotocols.Select(variables.Resolve).Select(p => p.Trim()).Where(p => p.Length > 0).Distinct())
                socket.Options.AddSubProtocol(p);
        }
        catch (ArgumentException ex)
        {
            socket.Dispose();
            throw new WebSocketConnectException("Invalid header or subprotocol: " + ex.Message, null);
        }

        WebSocketSession session = new(socket, clock, log) { Url = uri.ToString() };
        session.Log(StreamDirection.Info, "Connecting to " + uri);
        try
        {
            await socket.ConnectAsync(uri, cancellationToken);
        }
        catch (Exception ex) when (ex is WebSocketException or HttpRequestException or OperationCanceledException or IOException)
        {
            int? status = socket.HttpStatusCode == 0 ? null : (int)socket.HttpStatusCode;
            socket.Dispose();
            string text = ex is OperationCanceledException ? "Cancelled." : ex.Message;
            if (status is not null) text = $"HTTP {status}: {text}";
            throw new WebSocketConnectException(text, status);
        }

        session.HandshakeStatusCode = (int)socket.HttpStatusCode;
        session.HandshakeHeaders = socket.HttpResponseHeaders?
            .SelectMany(h => h.Value.Select(v => new ResponseHeader(h.Key, v))).ToList() ?? [];
        socket.HttpResponseHeaders = null;
        session.Log(StreamDirection.Info, string.IsNullOrEmpty(socket.SubProtocol) ? "Connected." : $"Connected (subprotocol: {socket.SubProtocol}).");
        session._receiveLoop = Task.Run(session.ReceiveLoopAsync);
        return session;
    }

    /// <summary>Không có lược đồ thì mặc định <c>ws://</c>; <c>http(s)://</c> đổi sang <c>ws(s)://</c>.</summary>
    public static string NormalizeUrl(string url)
    {
        url = url.Trim();
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return "ws://" + url[7..];
        if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return "wss://" + url[8..];
        return url.Contains("://", StringComparison.Ordinal) ? url : "ws://" + url;
    }

    /// <summary>Gửi một tin; <see cref="WebSocketPayloadType.Binary"/> nhận chuỗi base64.</summary>
    /// <exception cref="FormatException">Base64 không hợp lệ.</exception>
    /// <exception cref="InvalidOperationException">Kết nối không còn mở.</exception>
    public async Task SendAsync(WebSocketPayloadType type, string content, CancellationToken cancellationToken)
    {
        byte[] bytes = type == WebSocketPayloadType.Binary
            ? Convert.FromBase64String(content.Trim())
            : Encoding.UTF8.GetBytes(content);
        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            if (!IsOpen) throw new InvalidOperationException("WebSocket is not open.");
            await _socket.SendAsync(bytes, type == WebSocketPayloadType.Binary ? WebSocketMessageType.Binary : WebSocketMessageType.Text, true, cancellationToken);
        }
        catch (WebSocketException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }
        finally
        {
            _sendLock.Release();
        }
        Log(StreamDirection.Sent, type == WebSocketPayloadType.Binary ? FormatBinary(bytes) : content);
    }

    /// <summary>Đóng theo bắt tay chuẩn: gửi Close, chờ vòng nhận thấy server đáp (tối đa <see cref="CloseTimeout"/>), quá hạn thì cắt.</summary>
    public async Task CloseAsync(WebSocketCloseStatus status = WebSocketCloseStatus.NormalClosure, string? description = null)
    {
        if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            try
            {
                using CancellationTokenSource cts = new(CloseTimeout);
                await _socket.CloseOutputAsync(status, description ?? string.Empty, cts.Token);
                Log(StreamDirection.Sent, $"Close {(int)status} {description}".TrimEnd());
            }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
            {
            }
        }
        if (await Task.WhenAny(_receiveLoop, Task.Delay(CloseTimeout)) != _receiveLoop)
        {
            _socket.Abort();
            await _receiveCts.CancelAsync();
        }
        try { await _receiveLoop; }
        catch (Exception) { }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        await CloseAsync();
        _socket.Dispose();
        _receiveCts.Dispose();
        _sendLock.Dispose();
    }

    private async Task ReceiveLoopAsync()
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
        MemoryStream message = new();
        try
        {
            while (true)
            {
                ValueWebSocketReceiveResult r = await _socket.ReceiveAsync(buffer.AsMemory(), _receiveCts.Token);
                if (r.MessageType == WebSocketMessageType.Close)
                {
                    Log(StreamDirection.Info, $"Closed by server: {(int?)_socket.CloseStatus} {_socket.CloseStatusDescription}".TrimEnd());
                    if (_socket.State == WebSocketState.CloseReceived)
                    {
                        using CancellationTokenSource cts = new(CloseTimeout);
                        try { await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cts.Token); }
                        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException) { }
                    }
                    break;
                }
                if (message.Length + r.Count <= MaxMessageBytes) message.Write(buffer, 0, r.Count);
                if (!r.EndOfMessage) continue;
                byte[] data = message.ToArray();
                message.SetLength(0);
                Log(StreamDirection.Received, r.MessageType == WebSocketMessageType.Text ? Encoding.UTF8.GetString(data) : FormatBinary(data));
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or ObjectDisposedException)
        {
            Log(StreamDirection.Info, "Connection lost: " + ex.Message);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            message.Dispose();
            try { Closed?.Invoke(); }
            catch (Exception) { }
        }
    }

    private static string FormatBinary(byte[] data) => $"[binary {data.Length} bytes] {Convert.ToBase64String(data)}";

    private void Log(StreamDirection direction, string content)
    {
        try { _log(new StreamMessage(_clock.Elapsed, direction, content)); }
        catch (Exception) { }
    }
}
