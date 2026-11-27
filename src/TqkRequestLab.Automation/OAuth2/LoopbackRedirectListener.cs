using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web;

namespace TqkRequestLab.Automation.OAuth2;

/// <summary>
/// Nghe một lần redirect OAuth2 trên loopback (RFC 8252). Dùng <see cref="TcpListener"/> thay cho <c>HttpListener</c>
/// để không cần quyền admin/urlacl trên Windows. Sở hữu và dispose các socket nghe.
/// Nghe đúng host của redirect URI đã cấu hình (<c>127.0.0.1</c>, <c>[::1]</c>, hoặc cả hai cho <c>localhost</c>)
/// và gửi lại redirect URI nguyên văn cho server, vì server so khớp chính xác chuỗi đã đăng ký.
/// </summary>
internal sealed class LoopbackRedirectListener : IDisposable
{
    private const int MaxRequestBytes = 16 * 1024;

    private readonly TcpListener[] _listeners;
    private readonly string _path;
    private readonly string _expectedState;
    private readonly TimeSpan _readTimeout;

    /// <param name="redirectUri">null hoặc cổng 0 thì chọn cổng ngẫu nhiên, đường dẫn <c>/callback</c>.</param>
    /// <param name="expectedState">Redirect có state khác (tab cũ, trang lạ gọi vào) bị trả 400 và bỏ qua.</param>
    /// <param name="readTimeout">Thời gian tối đa đọc request trên một kết nối.</param>
    public LoopbackRedirectListener(string? redirectUri, string expectedState, TimeSpan readTimeout)
    {
        _expectedState = expectedState;
        _readTimeout = readTimeout;
        Uri? configured = null;
        if (!string.IsNullOrWhiteSpace(redirectUri) && !Uri.TryCreate(redirectUri.Trim(), UriKind.Absolute, out configured))
            throw new OAuth2Exception($"Redirect URI is not a valid URL: {redirectUri}");
        if (configured is not null && (!configured.IsLoopback || configured.Scheme != Uri.UriSchemeHttp))
            throw new OAuth2Exception($"Redirect URI must be an http loopback address: {redirectUri}");
        int port = configured?.Port ?? 0;
        _path = configured?.AbsolutePath is { Length: > 1 } p ? p : "/callback";

        List<TcpListener> listeners = [];
        try
        {
            IPAddress primary = configured is null ? IPAddress.Loopback
                : configured.HostNameType == UriHostNameType.IPv6 ? IPAddress.IPv6Loopback
                : IPAddress.TryParse(configured.Host, out IPAddress? ip) ? ip
                : IPAddress.Loopback; // localhost
            listeners.Add(Start(primary, port));
            port = ((IPEndPoint)listeners[0].LocalEndpoint).Port;
            if (configured is not null && configured.HostNameType == UriHostNameType.Dns && Socket.OSSupportsIPv6)
            {
                // Trình duyệt có thể phân giải localhost ra ::1 trước.
                try { listeners.Add(Start(IPAddress.IPv6Loopback, port)); }
                catch (SocketException) { }
            }
        }
        catch
        {
            foreach (TcpListener l in listeners) l.Dispose();
            throw;
        }
        _listeners = [.. listeners];

        RedirectUri = configured is not null && configured.Port == port
            ? redirectUri!.Trim()
            : $"http://{configured?.Host ?? "127.0.0.1"}:{port}{_path}";
    }

    public string RedirectUri { get; }

    private static TcpListener Start(IPAddress address, int port)
    {
        TcpListener listener = new(address, port);
        try
        {
            listener.Start();
        }
        catch
        {
            listener.Dispose();
            throw;
        }
        return listener;
    }

    /// <summary>
    /// Chờ trình duyệt gọi về với đúng state; trả query string của redirect. Request tới đường dẫn khác trả 404,
    /// sai state trả 400, kết nối không gửi xong request trong thời gian cho phép bị đóng; cả ba đều chờ tiếp.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> WaitAsync(CancellationToken cancellationToken)
    {
        Task<TcpClient>?[] pending = new Task<TcpClient>?[_listeners.Length];
        while (true)
        {
            for (int i = 0; i < _listeners.Length; i++)
                pending[i] ??= _listeners[i].AcceptTcpClientAsync(cancellationToken).AsTask();
            Task<TcpClient> done = await Task.WhenAny(pending!);
            pending[Array.IndexOf(pending, done)] = null;
            using TcpClient client = await done;
            IReadOnlyDictionary<string, string>? result = await HandleAsync(client, cancellationToken);
            if (result is not null) return result;
        }
    }

    /// <returns>null nếu kết nối này không phải redirect hợp lệ.</returns>
    private async Task<IReadOnlyDictionary<string, string>?> HandleAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_readTimeout);
        try
        {
            await using NetworkStream stream = client.GetStream();
            string? target = await ReadRequestTargetAsync(stream, timeout.Token);
            Uri? uri = target is null ? null : new Uri(new Uri("http://127.0.0.1"), target);
            if (uri is null || !string.Equals(uri.AbsolutePath, _path, StringComparison.Ordinal))
            {
                await WriteResponseAsync(stream, "404 Not Found", "Not found", timeout.Token);
                return null;
            }
            var query = HttpUtility.ParseQueryString(uri.Query);
            Dictionary<string, string> result = new(StringComparer.Ordinal);
            foreach (string? key in query.AllKeys)
                if (key is not null) result[key] = query[key] ?? string.Empty;
            if (!result.TryGetValue("state", out string? state) || state != _expectedState)
            {
                await WriteResponseAsync(stream, "400 Bad Request", "This sign-in response does not belong to the current request.", timeout.Token);
                return null;
            }
            string body = result.ContainsKey("error")
                ? "Sign-in failed. You can close this tab and return to TqkRequestLab."
                : "Sign-in complete. You can close this tab and return to TqkRequestLab.";
            await WriteResponseAsync(stream, "200 OK", body, timeout.Token);
            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null; // kết nối treo
        }
        catch (Exception ex) when (ex is IOException or SocketException or UriFormatException)
        {
            return null;
        }
    }

    private static async Task<string?> ReadRequestTargetAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[MaxRequestBytes];
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken);
            if (read == 0) break;
            total += read;
            if (Encoding.ASCII.GetString(buffer, 0, total).Contains("\r\n\r\n", StringComparison.Ordinal)) break;
        }
        string head = Encoding.ASCII.GetString(buffer, 0, total);
        int lineEnd = head.IndexOf("\r\n", StringComparison.Ordinal);
        string[] parts = (lineEnd < 0 ? head : head[..lineEnd]).Split(' ');
        return parts.Length >= 2 && parts[0] == "GET" && parts[1].StartsWith('/') ? parts[1] : null;
    }

    private static async Task WriteResponseAsync(NetworkStream stream, string status, string text, CancellationToken cancellationToken)
    {
        string html = "<!doctype html><html><body><p>" + WebUtility.HtmlEncode(text) + "</p></body></html>";
        byte[] body = Encoding.UTF8.GetBytes(html);
        string head = $"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken);
        await stream.WriteAsync(body, cancellationToken);
    }

    public void Dispose()
    {
        foreach (TcpListener listener in _listeners) listener.Dispose();
    }
}
