using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.Storage;

/// <summary>Codec của WebSocket (<c>*.ws.yaml</c>), SSE (<c>*.sse.yaml</c>) và GraphQL (<c>*.gql.yaml</c>).</summary>
public class StreamingCodecTests
{
    private static (WorkspaceStore Store, Workspace Ws) Open(TempDirectory dir)
    {
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        return (store, store.Load());
    }

    private static void AssertStable(WorkspaceStore store, WorkspaceRequest created, WorkspaceFolder parent)
    {
        string first = File.ReadAllText(created.FilePath);
        RequestItem back = store.Load().EnumerateRequests().Single().Request;
        Assert.False(store.SaveRequest(new WorkspaceRequest { FilePath = created.FilePath, Request = back, Parent = parent }));
        Assert.Equal(first, File.ReadAllText(created.FilePath));
    }

    [Fact]
    public void WebSocket_RoundTrip_IsStable()
    {
        using TempDirectory dir = new();
        (WorkspaceStore store, Workspace ws) = Open(dir);
        WorkspaceRequest created = store.CreateRequest(ws.Requests, new WebSocketRequestItem
        {
            Name = "Echo socket",
            Url = "ws://localhost:5000/ws",
            Subprotocols = ["chat", "json"],
            Headers = { ["X-A"] = "b" },
            Auth = new AuthSettings { Type = AuthType.Bearer, Token = "{{token}}" },
            MessageType = WebSocketPayloadType.Binary,
            Message = "AAEC",
        });

        Assert.EndsWith("echo-socket.ws.yaml", created.FilePath);
        string text = File.ReadAllText(created.FilePath);
        Assert.Contains("kind: websocket", text);
        Assert.Contains("messageType: binary", text);
        WebSocketRequestItem back = Assert.IsType<WebSocketRequestItem>(store.Load().EnumerateRequests().Single().Request);
        Assert.Equal(["chat", "json"], back.Subprotocols);
        Assert.Equal(WebSocketPayloadType.Binary, back.MessageType);
        Assert.Equal("AAEC\n", back.Message);
        Assert.Equal(AuthType.Bearer, back.Auth.Type);
        AssertStable(store, created, ws.Requests);
    }

    [Fact]
    public void Sse_RoundTrip_IsStable()
    {
        using TempDirectory dir = new();
        (WorkspaceStore store, Workspace ws) = Open(dir);
        WorkspaceRequest created = store.CreateRequest(ws.Requests, new SseRequestItem
        {
            Name = "Events",
            Method = "POST",
            Url = "{{base}}/events",
            Body = new RequestBody { Type = BodyType.Json, Content = "{\"a\":1}" },
        });

        Assert.EndsWith("events.sse.yaml", created.FilePath);
        SseRequestItem back = Assert.IsType<SseRequestItem>(store.Load().EnumerateRequests().Single().Request);
        Assert.Equal("POST", back.Method);
        Assert.Equal(BodyType.Json, back.Body.Type);
        AssertStable(store, created, ws.Requests);
    }

    [Fact]
    public void GraphQl_RoundTrip_IsStable()
    {
        using TempDirectory dir = new();
        (WorkspaceStore store, Workspace ws) = Open(dir);
        WorkspaceRequest created = store.CreateRequest(ws.Requests, new GraphQlRequestItem
        {
            Name = "Get user",
            Url = "http://localhost/graphql",
            Query = "query GetUser($id: ID!) {\n  user(id: $id) { name }\n}",
            VariablesJson = "{\"id\": \"{{userId}}\"}",
            OperationName = "GetUser",
        });

        Assert.EndsWith("get-user.gql.yaml", created.FilePath);
        string text = File.ReadAllText(created.FilePath);
        Assert.Contains("graphqlVariables: |", text);
        Assert.Contains("operationName: GetUser", text);
        GraphQlRequestItem back = Assert.IsType<GraphQlRequestItem>(store.Load().EnumerateRequests().Single().Request);
        Assert.StartsWith("query GetUser", back.Query);
        Assert.Equal("GetUser", back.OperationName);
        AssertStable(store, created, ws.Requests);
    }

    [Fact]
    public void FolderHeadersAndAuth_AreInherited_ByAllThreeKinds()
    {
        Workspace ws = new() { RootPath = "x", Settings = new WorkspaceSettings { Name = "w" }, Requests = new WorkspaceFolder { DirectoryPath = "x" } };
        ws.Requests.Settings.Headers["X-Team"] = "a";
        ws.Requests.Settings.Auth = new AuthSettings { Type = AuthType.Bearer, Token = "t" };
        RequestContextBuilder builder = new(ws);

        foreach (RequestItem r in new RequestItem[]
                 {
                     new WebSocketRequestItem { Name = "w" }, new SseRequestItem { Name = "s" }, new GraphQlRequestItem { Name = "g" },
                 })
        {
            RequestItem effective = builder.Build(r, ws.Requests, null).Request;
            (Dictionary<string, string> headers, AuthSettings auth) = effective switch
            {
                WebSocketRequestItem w => (w.Headers, w.Auth),
                SseRequestItem s => (s.Headers, s.Auth),
                GraphQlRequestItem g => (g.Headers, g.Auth),
                _ => throw new InvalidOperationException(),
            };
            Assert.Equal("a", headers["X-Team"]);
            Assert.Equal(AuthType.Bearer, auth.Type);
        }
    }
}
