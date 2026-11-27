using System.Diagnostics;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Protocols.WebSocket;

/// <summary>
/// Chạy một lượt <see cref="WebSocketRequestItem"/> không cần giao diện (vd chạy collection): kết nối, gửi tin soạn sẵn (nếu có),
/// nghe trong <see cref="ListenDuration"/> hoặc tới khi server đóng/người dùng huỷ, rồi đóng đúng cách.
/// Giao diện giữ kết nối sống bằng <see cref="WebSocketSession"/> trực tiếp.
/// </summary>
public sealed class WebSocketRequestExecutor : IRequestExecutor
{
    public string Kind => WebSocketRequestItem.KindName;

    public TimeSpan ListenDuration { get; set; } = TimeSpan.FromSeconds(2);

    public async Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (context.Request is not WebSocketRequestItem request)
            throw new ArgumentException($"Expected {nameof(WebSocketRequestItem)}.", nameof(context));

        Stopwatch sw = Stopwatch.StartNew();
        List<StreamMessage> log = new();
        void Log(StreamMessage m)
        {
            lock (log) log.Add(m);
            context.OnMessage?.Invoke(m);
        }
        List<StreamMessage> Snapshot()
        {
            lock (log) return new List<StreamMessage>(log);
        }

        WebSocketSession session;
        try
        {
            session = await WebSocketSession.ConnectAsync(request, context.Variables, Log, cancellationToken);
        }
        catch (WebSocketConnectException ex)
        {
            return new RequestResult { Error = ex.Message, StatusCode = ex.StatusCode, Elapsed = sw.Elapsed, Messages = Snapshot(), SentRequestLine = request.Url };
        }

        TimeSpan connected = sw.Elapsed;
        string? error = null;
        await using (session)
        {
            try
            {
                if (!string.IsNullOrEmpty(request.Message))
                    await session.SendAsync(request.MessageType, context.Variables.Resolve(request.Message), cancellationToken);
                await Task.WhenAny(session.Completion, Task.Delay(ListenDuration, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException)
            {
                error = ex.Message;
            }
        }

        return new RequestResult
        {
            StatusCode = session.HandshakeStatusCode,
            ReasonPhrase = "Switching Protocols",
            Headers = session.HandshakeHeaders,
            TimeToHeaders = connected,
            Elapsed = sw.Elapsed,
            SentRequestLine = "GET " + session.Url,
            Messages = Snapshot(),
            Error = error,
            IsSuccess = error is null,
        };
    }
}
