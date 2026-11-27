using System.Diagnostics;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Protocols.Http;

/// <summary>
/// Gửi <see cref="HttpRequestItem"/> bằng <see cref="HttpClient"/>.
/// Tự tạo handler thì tự dispose; handler nhận từ ngoài (vd trong test) thì KHÔNG dispose hộ.
/// Body đọc trọn trong <c>SendAsync</c> (<see cref="HttpCompletionOption.ResponseContentRead"/>) nên timeout phủ cả phần đọc body.
/// </summary>
public sealed class HttpRequestExecutor : IRequestExecutor, IDisposable
{
    private readonly HttpClient _client;

    public HttpRequestExecutor()
        : this(new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            UseCookies = false,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        }, true)
    {
    }

    /// <param name="disposeHandler">true nếu executor sở hữu <paramref name="handler"/>.</param>
    public HttpRequestExecutor(HttpMessageHandler handler, bool disposeHandler)
    {
        _client = new HttpClient(handler, disposeHandler) { Timeout = TimeSpan.FromSeconds(100) };
    }

    public string Kind => HttpRequestItem.KindName;

    public TimeSpan Timeout
    {
        get => _client.Timeout;
        set => _client.Timeout = value;
    }

    public async Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (context.Request is not HttpRequestItem request)
            throw new ArgumentException($"Expected {nameof(HttpRequestItem)}.", nameof(context));

        HttpRequestMessage message;
        try
        {
            message = new HttpRequestMessageBuilder(context.Variables).Build(request);
        }
        catch (Exception ex) when (ex is UriFormatException or FormatException or InvalidOperationException or ArgumentException)
        {
            return new RequestResult { Error = "Invalid request: " + ex.Message };
        }

        string requestLine = $"{message.Method} {message.RequestUri}";
        Stopwatch sw = Stopwatch.StartNew();
        using (message)
        {
            try
            {
                using HttpResponseMessage response = await _client.SendAsync(message, HttpCompletionOption.ResponseContentRead, cancellationToken);
                TimeSpan toHeaders = sw.Elapsed;
                byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                sw.Stop();
                return new RequestResult
                {
                    StatusCode = (int)response.StatusCode,
                    ReasonPhrase = response.ReasonPhrase,
                    Headers = CollectHeaders(response),
                    Body = body,
                    ContentType = response.Content.Headers.ContentType?.ToString(),
                    TimeToHeaders = toHeaders,
                    Elapsed = sw.Elapsed,
                    SentRequestLine = requestLine,
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new RequestResult { Error = "Cancelled.", Elapsed = sw.Elapsed, SentRequestLine = requestLine };
            }
            catch (TaskCanceledException)
            {
                return new RequestResult { Error = $"Timed out after {_client.Timeout.TotalSeconds:0}s.", Elapsed = sw.Elapsed, SentRequestLine = requestLine };
            }
            catch (HttpRequestException ex)
            {
                return new RequestResult { Error = ex.Message, Elapsed = sw.Elapsed, SentRequestLine = requestLine };
            }
        }
    }

    internal static List<ResponseHeader> CollectHeaders(HttpResponseMessage response)
    {
        List<ResponseHeader> list = new();
        foreach (KeyValuePair<string, IEnumerable<string>> h in response.Headers)
            foreach (string v in h.Value) list.Add(new ResponseHeader(h.Key, v));
        foreach (KeyValuePair<string, IEnumerable<string>> h in response.Content.Headers)
            foreach (string v in h.Value) list.Add(new ResponseHeader(h.Key, v));
        return list;
    }

    public void Dispose() => _client.Dispose();
}
