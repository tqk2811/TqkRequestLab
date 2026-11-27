using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Protocols.WebSocket;

namespace TqkRequestLab.Tests.Streaming;

public class WebSocketSessionCloseTests
{
    /// <summary>
    /// Server WebSocket tối giản bằng socket thô: bắt tay xong thì không đọc gì nữa, bộ đệm nhận nhỏ,
    /// nên tin lớn của client kẹt thật ở <c>SendAsync</c> (Kestrel đệm hết vào bộ nhớ nên không dùng được).
    /// </summary>
    private sealed class NonReadingServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<Socket> _clients = new();

        public NonReadingServer()
        {
            _listener.Server.ReceiveBufferSize = 8 * 1024;
            _listener.Start();
            _ = AcceptAsync();
        }

        public string Url => $"ws://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";

        private async Task AcceptAsync()
        {
            Socket s = await _listener.AcceptSocketAsync();
            lock (_clients) _clients.Add(s);
            byte[] buf = new byte[4096];
            StringBuilder head = new();
            while (!head.ToString().Contains("\r\n\r\n"))
            {
                int n = await s.ReceiveAsync(buf);
                if (n == 0) return;
                head.Append(Encoding.ASCII.GetString(buf, 0, n));
            }
            string key = head.ToString().Split("\r\n").First(l => l.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))[18..].Trim();
            string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            await s.SendAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"));
        }

        public void Dispose()
        {
            _listener.Dispose();
            lock (_clients) foreach (Socket s in _clients) s.Dispose();
        }
    }

    [Fact]
    public async Task OversizedMessage_IsTruncated_WithLogNote()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        ConcurrentQueue<StreamMessage> log = new();
        await using WebSocketSession session = await WebSocketSession.ConnectAsync(new WebSocketRequestItem { Name = "w", Url = server.WsAddress + "/ws" },
            new VariableResolver([]), log.Enqueue, CancellationToken.None);
        int size = 16 * 1024 * 1024 + 1000;

        await session.SendAsync(WebSocketPayloadType.Text, "big:" + size, CancellationToken.None);
        StreamMessage? received = null;
        for (int i = 0; i < 200 && received is null; i++)
        {
            received = log.FirstOrDefault(m => m.Direction == StreamDirection.Received && m.Content.Contains("[binary", StringComparison.Ordinal));
            if (received is null) await Task.Delay(50);
        }

        Assert.NotNull(received);
        Assert.Contains("truncated 1000 bytes", received.Content);
    }

    [Fact]
    public async Task Dispose_WhileSendIsBlocked_DoesNotThrow_AndEndsReceiveLoop()
    {
        using NonReadingServer server = new();
        ConcurrentQueue<StreamMessage> log = new();
        WebSocketSession session = await WebSocketSession.ConnectAsync(new WebSocketRequestItem { Name = "w", Url = server.Url },
            new VariableResolver([]), log.Enqueue, CancellationToken.None);

        // Gửi liên tục tới khi một lần gửi kẹt (bộ đệm TCP loopback của Windows có thể rất lớn).
        string chunk = Convert.ToBase64String(new byte[4 * 1024 * 1024]);
        Task send = Task.CompletedTask;
        for (int i = 0; i < 256 && send.IsCompleted; i++)
        {
            send = session.SendAsync(WebSocketPayloadType.Binary, chunk, CancellationToken.None);
            await Task.WhenAny(send, Task.Delay(300));
            if (send.IsFaulted) await send;
        }
        Assert.False(send.IsCompleted, "send never blocked");

        // Không lấy được lượt gửi trong CloseTimeout thì cắt ngay, không chờ thêm một CloseTimeout cho vòng nhận.
        await session.DisposeAsync().AsTask().WaitAsync(WebSocketSession.CloseTimeout * 1.6);

        await session.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(session.Completion.IsFaulted);
        await Assert.ThrowsAnyAsync<Exception>(() => send);
    }
}
