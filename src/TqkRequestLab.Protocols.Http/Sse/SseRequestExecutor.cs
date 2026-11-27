using TqkRequestLab.Protocols.Http.Sse.Models;
using System.Diagnostics;
using System.Text;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Protocols.Http.Sse;

/// <summary>
/// Gửi <see cref="SseRequestItem"/> rồi đọc stream <c>text/event-stream</c>: mỗi event báo qua <see cref="RequestExecutionContext.OnMessage"/>
/// ngay khi ghép xong, tới khi server đóng hoặc người dùng huỷ (huỷ là cách dừng bình thường, không tính lỗi).
/// <see cref="ConnectTimeout"/> chỉ phủ tới lúc nhận header; phần đọc stream chỉ dừng theo token của người gọi.
/// Tự tạo handler thì tự dispose; handler nhận từ ngoài thì KHÔNG dispose hộ.
/// </summary>
public sealed class SseRequestExecutor : IRequestExecutor, IDisposable
{
    /// <summary>Giới hạn phần văn bản thô giữ lại làm body kết quả, tránh stream dài ăn hết bộ nhớ.</summary>
    public const int MaxRawBodyChars = 1024 * 1024;

    private readonly HttpClient _client;

    public SseRequestExecutor()
        : this(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = true }, true)
    {
    }

    /// <param name="disposeHandler">true nếu executor sở hữu <paramref name="handler"/>.</param>
    public SseRequestExecutor(HttpMessageHandler handler, bool disposeHandler)
    {
        _client = new HttpClient(handler, disposeHandler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    }

    public string Kind => SseRequestItem.KindName;

    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(100);

    /// <summary>Số ký tự tối đa giữ của một dòng; phần thừa bị bỏ và báo trong log, chặn server gửi dòng vô tận làm phình bộ nhớ.</summary>
    public int MaxLineChars { get; set; } = 1024 * 1024;

    public async Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (context.Request is not SseRequestItem request)
            throw new ArgumentException($"Expected {nameof(SseRequestItem)}.", nameof(context));

        HttpRequestMessage message;
        try
        {
            message = new HttpRequestMessageBuilder(context.Variables).Build(request.ToHttpRequest());
        }
        catch (Exception ex) when (ex is UriFormatException or FormatException or InvalidOperationException or ArgumentException)
        {
            return new RequestResult { Error = "Invalid request: " + ex.Message };
        }
        if (!message.Headers.Accept.Any()) message.Headers.TryAddWithoutValidation("Accept", "text/event-stream");
        message.Headers.CacheControl ??= new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };

        string requestLine = $"{message.Method} {message.RequestUri}";
        Stopwatch sw = Stopwatch.StartNew();
        List<StreamMessage> log = new();
        void Log(StreamDirection direction, string content)
        {
            StreamMessage m = new(sw.Elapsed, direction, content);
            log.Add(m);
            context.OnMessage?.Invoke(m);
        }

        using (message)
        {
            HttpResponseMessage response;
            using (CancellationTokenSource connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                connectCts.CancelAfter(ConnectTimeout);
                try
                {
                    response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, connectCts.Token);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return new RequestResult { Error = "Cancelled.", Elapsed = sw.Elapsed, SentRequestLine = requestLine };
                }
                catch (OperationCanceledException)
                {
                    return new RequestResult { Error = $"Timed out after {ConnectTimeout.TotalSeconds:0}s.", Elapsed = sw.Elapsed, SentRequestLine = requestLine };
                }
                catch (HttpRequestException ex)
                {
                    return new RequestResult { Error = ex.Message, Elapsed = sw.Elapsed, SentRequestLine = requestLine };
                }
            }

            using (response)
            {
                TimeSpan toHeaders = sw.Elapsed;
                StringBuilder raw = new();
                string? error = null;
                string? contentType = response.Content.Headers.ContentType?.MediaType;
                bool isStream = string.Equals(contentType, "text/event-stream", StringComparison.OrdinalIgnoreCase);
                if (response.IsSuccessStatusCode && !isStream)
                    Log(StreamDirection.Info, $"Content-Type is '{contentType}', not text/event-stream; reading as events anyway.");
                int count = 0;
                try
                {
                    await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                    using StreamReader streamReader = new(stream, Encoding.UTF8);
                    BoundedLineReader reader = new(streamReader, MaxLineChars);
                    SseParser parser = new();
                    while (await reader.ReadLineAsync(cancellationToken) is { } line)
                    {
                        if (reader.LastDropped > 0) Log(StreamDirection.Info, $"Line longer than {MaxLineChars} chars: truncated {reader.LastDropped} chars.");
                        if (raw.Length < MaxRawBodyChars) raw.Append(line).Append('\n');
                        // Response lỗi (4xx/5xx) thường không phải event stream: chỉ giữ body để xem.
                        if (!response.IsSuccessStatusCode) continue;
                        if (parser.PushLine(line) is { } e)
                        {
                            count++;
                            Log(StreamDirection.Received, e.Format());
                        }
                    }
                    if (response.IsSuccessStatusCode) Log(StreamDirection.Info, $"Stream closed by server ({count} events).");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    Log(StreamDirection.Info, $"Stopped ({count} events).");
                }
                catch (Exception ex) when (ex is IOException or HttpRequestException)
                {
                    error = ex.Message;
                    Log(StreamDirection.Info, "Stream error: " + ex.Message);
                }
                sw.Stop();
                return new RequestResult
                {
                    StatusCode = (int)response.StatusCode,
                    ReasonPhrase = response.ReasonPhrase,
                    Headers = HttpRequestExecutor.CollectHeaders(response),
                    Body = Encoding.UTF8.GetBytes(raw.ToString()),
                    ContentType = response.Content.Headers.ContentType?.ToString(),
                    TimeToHeaders = toHeaders,
                    Elapsed = sw.Elapsed,
                    SentRequestLine = requestLine,
                    Messages = log,
                    Error = error,
                };
            }
        }
    }

    public void Dispose() => _client.Dispose();
}
