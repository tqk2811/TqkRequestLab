using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web;

namespace TqkRequestLab.Automation.OAuth2;

/// <summary>
/// Nghe một lần redirect OAuth2 trên loopback (RFC 8252). Dùng <see cref="TcpListener"/> thay cho <c>HttpListener</c>
/// để không cần quyền admin/urlacl trên Windows. Sở hữu và dispose socket nghe.
/// </summary>
internal sealed class LoopbackRedirectListener : IDisposable
{
    private const int MaxRequestBytes = 16 * 1024;

    private readonly TcpListener _listener;
    private readonly string _path;

    /// <param name="redirectUri">null hoặc cổng 0 thì chọn cổng ngẫu nhiên, đường dẫn <c>/callback</c>.</param>
    public LoopbackRedirectListener(string? redirectUri)
    {
        Uri? configured = string.IsNullOrWhiteSpace(redirectUri) ? null : new Uri(redirectUri);
        if (configured is not null && !configured.IsLoopback)
            throw new OAuth2Exception($"Redirect URI must be a loopback address: {redirectUri}");
        int port = configured?.Port ?? 0;
        _path = configured?.AbsolutePath is { Length: > 1 } p ? p : "/callback";
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        int actualPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
        string host = configured is not null && configured.Host != "[::1]" ? configured.Host : "127.0.0.1";
        RedirectUri = $"http://{host}:{actualPort}{_path}";
    }

    public string RedirectUri { get; }

    /// <summary>Chờ trình duyệt gọi về; trả query string của redirect. Request tới đường dẫn khác thì trả 404 rồi chờ tiếp.</summary>
    public async Task<IReadOnlyDictionary<string, string>> WaitAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            using TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken);
            await using NetworkStream stream = client.GetStream();
            string? target = await ReadRequestTargetAsync(stream, cancellationToken);
            Uri? uri = target is null ? null : new Uri(new Uri("http://127.0.0.1"), target);
            if (uri is null || !string.Equals(uri.AbsolutePath, _path, StringComparison.Ordinal))
            {
                await WriteResponseAsync(stream, "404 Not Found", "Not found", cancellationToken);
                continue;
            }
            var query = HttpUtility.ParseQueryString(uri.Query);
            Dictionary<string, string> result = new(StringComparer.Ordinal);
            foreach (string? key in query.AllKeys)
                if (key is not null) result[key] = query[key] ?? string.Empty;
            string body = result.ContainsKey("error")
                ? "Sign-in failed. You can close this tab and return to TqkRequestLab."
                : "Sign-in complete. You can close this tab and return to TqkRequestLab.";
            await WriteResponseAsync(stream, "200 OK", body, cancellationToken);
            return result;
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

    public void Dispose() => _listener.Dispose();
}
