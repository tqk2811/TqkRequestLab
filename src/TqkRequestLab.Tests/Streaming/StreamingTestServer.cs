using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TqkRequestLab.Tests.Streaming;

/// <summary>
/// Server Kestrel trong process test (cổng ngẫu nhiên) cho WebSocket (<c>/ws</c>), SSE (<c>/sse</c>, <c>/sse/hold</c>) và GraphQL (<c>/graphql</c>).
/// </summary>
public sealed class StreamingTestServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private StreamingTestServer(WebApplication app, string address)
    {
        _app = app;
        Address = address;
    }

    /// <summary>Gốc http, vd <c>http://127.0.0.1:5123</c>.</summary>
    public string Address { get; }

    public string WsAddress => "ws" + Address[4..];

    /// <summary>Close status server nhận được ở lần đóng gần nhất của <c>/ws</c>.</summary>
    public TaskCompletionSource<WebSocketCloseStatus?> ClientClosed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string? LastAuthorization { get; private set; }

    public static async Task<StreamingTestServer> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        WebApplication app = builder.Build();
        StreamingTestServer? self = null;
        app.UseWebSockets();
        app.Use(async (ctx, next) =>
        {
            if (self is not null && ctx.Request.Headers.Authorization.Count > 0) self.LastAuthorization = ctx.Request.Headers.Authorization.ToString();
            await next();
        });
        app.Map("/ws", async ctx => await self!.HandleWebSocketAsync(ctx));
        app.MapGet("/sse", async ctx =>
        {
            ctx.Response.ContentType = "text/event-stream";
            await ctx.Response.WriteAsync(": comment\n\nevent: tick\nid: 1\ndata: a\n\ndata: line1\r\ndata: line2\r\n\r\nretry: 500\ndata:no-space\n\n");
        });
        app.MapGet("/sse/longline", async ctx =>
        {
            ctx.Response.ContentType = "text/event-stream";
            await ctx.Response.WriteAsync("data: " + new string('x', 5000) + "\n\ndata: after\n\n");
        });
        app.MapGet("/sse/hold", async (HttpContext ctx, CancellationToken ct) =>
        {
            ctx.Response.ContentType = "text/event-stream";
            await ctx.Response.WriteAsync("data: first\n\n", ct);
            await ctx.Response.Body.FlushAsync(ct);
            try { await Task.Delay(Timeout.Infinite, ct); }
            catch (OperationCanceledException) { }
        });
        app.MapPost("/graphql", async (HttpContext ctx, CancellationToken ct) =>
        {
            JsonObject body = (await JsonNode.ParseAsync(ctx.Request.Body, cancellationToken: ct))!.AsObject();
            string query = body["query"]!.GetValue<string>();
            ctx.Response.ContentType = "application/json";
            if (query.Contains("__schema", StringComparison.Ordinal))
            {
                await ctx.Response.WriteAsync(IntrospectionJson, ct);
                return;
            }
            if (query.Contains("fail", StringComparison.Ordinal))
            {
                await ctx.Response.WriteAsync("{\"data\":null,\"errors\":[{\"message\":\"boom\"}]}", ct);
                return;
            }
            JsonObject reply = new()
            {
                ["data"] = new JsonObject
                {
                    ["echo"] = body["variables"]?["name"]?.DeepClone(),
                    ["operationName"] = body["operationName"]?.DeepClone(),
                    ["query"] = query,
                },
            };
            await ctx.Response.WriteAsync(reply.ToJsonString(), ct);
        });
        await app.StartAsync();
        string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        self = new StreamingTestServer(app, address);
        return self;
    }

    private const string IntrospectionJson = """
        {"data":{"__schema":{"queryType":{"name":"Query"},"mutationType":null,"subscriptionType":null,"types":[
          {"kind":"OBJECT","name":"Query","fields":[
            {"name":"user","description":"Find a user","type":{"kind":"OBJECT","name":"User","ofType":null}},
            {"name":"users","description":null,"type":{"kind":"NON_NULL","name":null,"ofType":{"kind":"LIST","name":null,"ofType":{"kind":"OBJECT","name":"User","ofType":null}}}}],
           "inputFields":null},
          {"kind":"OBJECT","name":"User","fields":[{"name":"id","description":null,"type":{"kind":"SCALAR","name":"ID","ofType":null}},
            {"name":"name","description":null,"type":{"kind":"SCALAR","name":"String","ofType":null}}],"inputFields":null},
          {"kind":"OBJECT","name":"__Type","fields":[],"inputFields":null}]}}}
        """;

    private async Task HandleWebSocketAsync(HttpContext ctx)
    {
        if (!ctx.WebSockets.IsWebSocketRequest)
        {
            ctx.Response.StatusCode = 400;
            return;
        }
        if (ctx.Request.Query.ContainsKey("deny"))
        {
            ctx.Response.StatusCode = 403;
            return;
        }
        string? protocol = ctx.WebSockets.WebSocketRequestedProtocols.FirstOrDefault(p => p == "chat");
        using WebSocket ws = await ctx.WebSockets.AcceptWebSocketAsync(protocol);
        await ws.SendAsync(Encoding.UTF8.GetBytes("hello " + ctx.Request.Headers["X-Test"]), WebSocketMessageType.Text, true, CancellationToken.None);
        byte[] buffer = new byte[64 * 1024];
        while (true)
        {
            WebSocketReceiveResult r = await ws.ReceiveAsync(buffer, CancellationToken.None);
            if (r.MessageType == WebSocketMessageType.Close)
            {
                ClientClosed.TrySetResult(r.CloseStatus);
                await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
                return;
            }
            string text = Encoding.UTF8.GetString(buffer, 0, r.Count);
            if (r.MessageType == WebSocketMessageType.Text && text == "close-me")
            {
                await ws.CloseAsync(WebSocketCloseStatus.PolicyViolation, "asked", CancellationToken.None);
                return;
            }
            if (r.MessageType == WebSocketMessageType.Text && text.StartsWith("big:", StringComparison.Ordinal))
            {
                // Một tin nhị phân N byte, gửi thành nhiều khung.
                int size = int.Parse(text[4..]);
                byte[] chunk = new byte[1024 * 1024];
                for (int sent = 0; sent < size; sent += chunk.Length)
                    await ws.SendAsync(chunk.AsMemory(0, Math.Min(chunk.Length, size - sent)), WebSocketMessageType.Binary, sent + chunk.Length >= size, CancellationToken.None);
                continue;
            }
            byte[] reply = r.MessageType == WebSocketMessageType.Text ? Encoding.UTF8.GetBytes("echo: " + text) : buffer[..r.Count];
            await ws.SendAsync(reply, r.MessageType, true, CancellationToken.None);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
