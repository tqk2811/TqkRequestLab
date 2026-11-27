using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Protocols.Http;
using TqkRequestLab.Protocols.Http.GraphQl;
using TqkRequestLab.Protocols.Http.Sse;
using TqkRequestLab.Protocols.Http.Sse.Models;
using TqkRequestLab.Protocols.WebSocket;

namespace TqkRequestLab.Tests.Streaming;

public class StreamingExecutorTests
{
    private static RequestExecutionContext Context(RequestItem request, Dictionary<string, string>? vars = null, Action<StreamMessage>? onMessage = null)
        => new(request, new VariableResolver([vars ?? new()])) { OnMessage = onMessage };

    [Fact]
    public void SseParser_FollowsSpec()
    {
        SseParser p = new();
        List<SseEvent> events = new();
        foreach (string line in new[] { ": c", "event: tick", "id: 7", "data: a", "data:b", "", "retry: x1", "retry: 300", "", "data: lost" })
            if (p.PushLine(line) is { } e) events.Add(e);

        Assert.Equal(2, events.Count);
        Assert.Equal(new SseEvent("tick", "7", "a\nb", null), events[0]);
        Assert.Equal(300, events[1].Retry);
    }

    [Fact]
    public async Task Sse_ReadsAllEvents_UntilServerCloses()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        using SseRequestExecutor executor = new();
        ConcurrentQueue<StreamMessage> live = new();

        RequestResult r = await executor.ExecuteAsync(Context(new SseRequestItem { Name = "s", Url = "{{base}}/sse" },
            new() { ["base"] = server.Address }, live.Enqueue));

        Assert.True(r.IsSuccess, r.Error);
        string[] received = r.Messages.Where(m => m.Direction == StreamDirection.Received).Select(m => m.Content).ToArray();
        // Last event ID giữ qua các event sau theo đặc tả.
        Assert.Equal(["event: tick\nid: 1\na", "id: 1\nline1\nline2", "id: 1\nretry: 500\nno-space"], received);
        Assert.Equal(r.Messages.Count, live.Count);
        Assert.Contains("data: a", Encoding.UTF8.GetString(r.Body));
    }

    [Fact]
    public void SseParser_KeepsLastEventId_AcrossEvents()
    {
        SseParser p = new();
        List<SseEvent> events = new();
        foreach (string line in new[] { "id: 5", "data: a", "", "data: b", "" })
            if (p.PushLine(line) is { } e) events.Add(e);

        Assert.Equal(["5", "5"], events.Select(e => e.Id));
    }

    [Fact]
    public async Task Sse_LongLine_IsCappedAndReported()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        using SseRequestExecutor executor = new() { MaxLineChars = 1000 };

        RequestResult r = await executor.ExecuteAsync(Context(new SseRequestItem { Name = "s", Url = server.Address + "/sse/longline" }));

        Assert.True(r.IsSuccess, r.Error);
        List<StreamMessage> received = r.Messages.Where(m => m.Direction == StreamDirection.Received).ToList();
        Assert.Equal(2, received.Count);
        Assert.Contains(new string('x', 994), received[0].Content);
        Assert.DoesNotContain(new string('x', 995), received[0].Content);
        Assert.Contains(r.Messages, m => m.Direction == StreamDirection.Info && m.Content.Contains("truncated 4006", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sse_StopByCancel_ReturnsEventsSoFar()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        using SseRequestExecutor executor = new();
        using CancellationTokenSource cts = new();
        RequestResult r = await executor.ExecuteAsync(Context(new SseRequestItem { Name = "s", Url = server.Address + "/sse/hold" }, onMessage: m =>
        {
            if (m.Direction == StreamDirection.Received) cts.Cancel();
        }), cts.Token);

        Assert.True(r.IsSuccess, r.Error);
        Assert.Equal(200, r.StatusCode);
        Assert.Equal("first", r.Messages.Single(m => m.Direction == StreamDirection.Received).Content);
        Assert.StartsWith("Stopped", r.Messages[^1].Content);
    }

    [Fact]
    public void GraphQl_ErrorCopy_KeepsEveryResultField()
    {
        RequestResult full = new()
        {
            StatusCode = 200, ReasonPhrase = "OK", Headers = [new ResponseHeader("a", "b")], Body = [1], ContentType = "application/json",
            TimeToHeaders = TimeSpan.FromMilliseconds(1), Elapsed = TimeSpan.FromMilliseconds(2), Error = "e", SentRequestLine = "POST x",
            Trailers = [new ResponseHeader("t", "1")], Messages = [new StreamMessage(TimeSpan.Zero, StreamDirection.Info, "m")], StatusLabel = "old",
        };
        // Copy là private: gọi qua reflection để chặn việc thêm trường vào RequestResult mà quên chép.
        System.Reflection.MethodInfo copy = typeof(GraphQlRequestExecutor).GetMethod("Copy", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        RequestResult copied = (RequestResult)copy.Invoke(null, [full, false, "GraphQL errors"])!;

        foreach (System.Reflection.PropertyInfo p in typeof(RequestResult).GetProperties())
        {
            if (p.Name is nameof(RequestResult.StatusLabel) or nameof(RequestResult.IsSuccess)) continue;
            Assert.True(Equals(p.GetValue(full), p.GetValue(copied)), p.Name);
        }
    }

    [Fact]
    public async Task GraphQl_ResolvesVariablesOnlyOnce()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        using HttpRequestExecutor http = new();
        GraphQlRequestExecutor executor = new(http);
        // Biến tự tham chiếu: một lượt thay dừng ở MaxDepth và để lại "{{loop}}"; lượt thứ hai sẽ nở thêm.
        Dictionary<string, string> vars = new() { ["loop"] = "x{{loop}}" };
        string once = new VariableResolver([vars]).Resolve("{{loop}}");

        RequestResult r = await executor.ExecuteAsync(Context(new GraphQlRequestItem
        {
            Name = "g",
            Url = server.Address + "/graphql",
            Query = "query Q { echo }",
            VariablesJson = "{\"name\": \"{{loop}}\"}",
        }, vars));

        Assert.True(r.IsSuccess, r.Error);
        using JsonDocument doc = JsonDocument.Parse(r.Body);
        Assert.Equal(once, doc.RootElement.GetProperty("data").GetProperty("echo").GetString());
    }

    [Fact]
    public async Task GraphQl_SendsQueryVariablesAndOperationName()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        using HttpRequestExecutor http = new();
        GraphQlRequestExecutor executor = new(http);

        RequestResult r = await executor.ExecuteAsync(Context(new GraphQlRequestItem
        {
            Name = "g",
            Url = server.Address + "/graphql",
            Query = "query Q { echo }",
            VariablesJson = "{\"name\": \"{{who}}\"}",
            OperationName = "Q",
            Auth = new AuthSettings { Type = AuthType.Bearer, Token = "{{tok}}" },
        }, new() { ["who"] = "Ann", ["tok"] = "secret" }));

        Assert.True(r.IsSuccess, r.Error);
        using JsonDocument doc = JsonDocument.Parse(r.Body);
        Assert.Equal("Ann", doc.RootElement.GetProperty("data").GetProperty("echo").GetString());
        Assert.Equal("Q", doc.RootElement.GetProperty("data").GetProperty("operationName").GetString());
        Assert.Equal("Bearer secret", server.LastAuthorization);
    }

    [Fact]
    public async Task GraphQl_ErrorsArray_IsNotSuccess_AndBadVariablesIsError()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        using HttpRequestExecutor http = new();
        GraphQlRequestExecutor executor = new(http);

        RequestResult failed = await executor.ExecuteAsync(Context(new GraphQlRequestItem { Name = "g", Url = server.Address + "/graphql", Query = "{ fail }" }));
        Assert.False(failed.IsSuccess);
        Assert.Equal(200, failed.StatusCode);
        Assert.Contains("boom", Encoding.UTF8.GetString(failed.Body));

        RequestResult bad = await executor.ExecuteAsync(Context(new GraphQlRequestItem { Name = "g", Url = server.Address + "/graphql", Query = "{ a }", VariablesJson = "[1]" }));
        Assert.NotNull(bad.Error);
    }

    [Fact]
    public async Task GraphQl_Introspection_BuildsSchema()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        using HttpRequestExecutor http = new();
        GraphQlIntrospector introspector = new(new GraphQlRequestExecutor(http));

        GraphQlSchema schema = await introspector.LoadAsync(Context(new GraphQlRequestItem { Name = "g", Url = server.Address + "/graphql" }), CancellationToken.None);

        Assert.Equal("Query", schema.QueryType);
        Assert.DoesNotContain("__Type", schema.Types.Keys);
        Assert.Equal("[User]!", schema.Types["Query"].Single(f => f.Name == "users").TypeName);
        Assert.Equal("User", schema.FindFieldType("Query", "users"));
        Assert.Equal(["id", "name"], schema.Types["User"].Select(f => f.Name));
    }

    [Fact]
    public async Task WebSocket_Session_SendsTextAndBinary_WithHeadersAndSubprotocol_AndClosesCleanly()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        ConcurrentQueue<StreamMessage> log = new();
        SemaphoreSlim received = new(0);
        WebSocketRequestItem request = new()
        {
            Name = "w",
            Url = "{{ws}}/ws",
            Headers = { ["X-Test"] = "{{who}}" },
            Subprotocols = ["chat", "other"],
            Auth = new AuthSettings { Type = AuthType.Bearer, Token = "t1" },
        };
        WebSocketSession session = await WebSocketSession.ConnectAsync(request, new VariableResolver([new Dictionary<string, string> { ["ws"] = server.WsAddress, ["who"] = "bob" }]), m =>
        {
            log.Enqueue(m);
            if (m.Direction == StreamDirection.Received) received.Release();
        }, CancellationToken.None);

        Assert.Equal("chat", session.SubProtocol);
        Assert.Equal(101, session.HandshakeStatusCode);
        Assert.Equal("Bearer t1", server.LastAuthorization);
        await session.SendAsync(WebSocketPayloadType.Text, "hi", CancellationToken.None);
        await session.SendAsync(WebSocketPayloadType.Binary, Convert.ToBase64String([1, 2, 3]), CancellationToken.None);
        await Assert.ThrowsAsync<FormatException>(() => session.SendAsync(WebSocketPayloadType.Binary, "not base64!", CancellationToken.None));
        for (int i = 0; i < 3; i++) Assert.True(await received.WaitAsync(TimeSpan.FromSeconds(10)));

        string[] got = log.Where(m => m.Direction == StreamDirection.Received).Select(m => m.Content).ToArray();
        Assert.Equal(["hello bob", "echo: hi", "[binary 3 bytes] AQID"], got);

        await session.DisposeAsync();
        Assert.Equal(WebSocketCloseStatus.NormalClosure, await server.ClientClosed.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(session.Completion.IsCompleted);
        Assert.False(session.IsOpen);
        Assert.Contains(log, m => m.Direction == StreamDirection.Info && m.Content.Contains("bye"));
    }

    [Fact]
    public async Task WebSocket_ServerClose_EndsSession()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        ConcurrentQueue<StreamMessage> log = new();
        await using WebSocketSession session = await WebSocketSession.ConnectAsync(new WebSocketRequestItem { Name = "w", Url = server.WsAddress + "/ws" },
            new VariableResolver([]), log.Enqueue, CancellationToken.None);
        bool closedEvent = false;
        session.Closed += () => closedEvent = true;

        await session.SendAsync(WebSocketPayloadType.Text, "close-me", CancellationToken.None);
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(closedEvent);
        Assert.Contains(log, m => m.Content.StartsWith("Closed by server: 1008 asked", StringComparison.Ordinal));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SendAsync(WebSocketPayloadType.Text, "x", CancellationToken.None));
    }

    [Fact]
    public async Task WebSocket_Executor_OneShot_AndRejectedHandshake()
    {
        await using StreamingTestServer server = await StreamingTestServer.StartAsync();
        WebSocketRequestExecutor executor = new() { ListenDuration = TimeSpan.FromMilliseconds(500) };

        RequestResult ok = await executor.ExecuteAsync(Context(new WebSocketRequestItem { Name = "w", Url = server.Address + "/ws", Message = "{{m}}" }, new() { ["m"] = "ping" }));
        Assert.True(ok.IsSuccess, ok.Error);
        Assert.Equal(101, ok.StatusCode);
        Assert.Contains(ok.Messages, m => m.Direction == StreamDirection.Received && m.Content == "echo: ping");
        Assert.Contains(ok.Messages, m => m.Direction == StreamDirection.Sent && m.Content == "ping");

        RequestResult denied = await executor.ExecuteAsync(Context(new WebSocketRequestItem { Name = "w", Url = server.WsAddress + "/ws?deny=1" }));
        Assert.False(denied.IsSuccess);
        Assert.Equal(403, denied.StatusCode);
    }
}
