using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Protocols.Mcp;
using TqkRequestLab.Tests.McpServer;

namespace TqkRequestLab.Tests.Mcp;

public class McpRequestExecutorTests
{
    private static RequestExecutionContext Context(McpRequestItem request, Dictionary<string, string>? vars = null)
        => new(request, new VariableResolver([vars ?? new()]));

    private static string Text(RequestResult r) => Encoding.UTF8.GetString(r.Body);

    /// <summary>Server MCP Streamable HTTP chạy trong process test (Kestrel, cổng ngẫu nhiên).</summary>
    private sealed class HttpServer : IAsyncDisposable
    {
        private readonly WebApplication _app;

        private HttpServer(WebApplication app, string url)
        {
            _app = app;
            Url = url;
        }

        public string Url { get; }

        public string? LastAuthorization { get; private set; }

        public static async Task<HttpServer> StartAsync()
        {
            WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddMcpServer().WithHttpTransport().WithTools<SampleTools>().WithResources<SampleResources>().WithPrompts<SamplePrompts>();
            WebApplication app = builder.Build();
            HttpServer? self = null;
            app.Use(async (ctx, next) =>
            {
                if (self is not null && ctx.Request.Headers.Authorization.Count > 0) self.LastAuthorization = ctx.Request.Headers.Authorization.ToString();
                await next();
            });
            app.MapMcp("/mcp");
            await app.StartAsync();
            string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            self = new HttpServer(app, address + "/mcp");
            return self;
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    private static McpRequestItem Stdio(McpOperation op, string target = "", string args = "{}") => new()
    {
        Name = "stdio",
        Transport = McpTransportType.Stdio,
        Command = "dotnet",
        Arguments = [Path.Combine(AppContext.BaseDirectory, "TqkRequestLab.Tests.McpServer.dll")],
        Operation = op,
        Target = target,
        ArgumentsJson = args,
    };

    [Fact]
    public async Task Http_ListTools_ReturnsSchemas_AndSendsHeaders()
    {
        await using HttpServer server = await HttpServer.StartAsync();
        McpRequestItem req = new()
        {
            Name = "http",
            Transport = McpTransportType.Http,
            Url = "{{mcpUrl}}",
            Headers = { ["Authorization"] = "Bearer {{token}}" },
            Operation = McpOperation.ListTools,
        };

        RequestResult result = await new McpRequestExecutor().ExecuteAsync(Context(req, new() { ["mcpUrl"] = server.Url, ["token"] = "t1" }));

        Assert.Null(result.Error);
        Assert.True(result.IsSuccess);
        using JsonDocument doc = JsonDocument.Parse(Text(result));
        JsonElement echo = doc.RootElement.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "echo");
        Assert.Equal("string", echo.GetProperty("inputSchema").GetProperty("properties").GetProperty("text").GetProperty("type").GetString());
        Assert.Equal("Bearer t1", server.LastAuthorization);
    }

    [Fact]
    public async Task Http_CallTool_ResourceAndPrompt()
    {
        await using HttpServer server = await HttpServer.StartAsync();
        McpRequestExecutor executor = new();
        McpRequestItem Make(McpOperation op, string target, string args = "{}") => new()
        {
            Name = "http", Transport = McpTransportType.Http, Url = server.Url, Operation = op, Target = target, ArgumentsJson = args,
        };

        RequestResult call = await executor.ExecuteAsync(Context(Make(McpOperation.CallTool, "echo", "{\"text\":\"ab\",\"repeat\":2}")));
        Assert.True(call.IsSuccess, Text(call));
        Assert.Contains("abab", Text(call));

        RequestResult read = await executor.ExecuteAsync(Context(Make(McpOperation.ReadResource, "test://readme")));
        Assert.True(read.IsSuccess, Text(read));
        Assert.Contains("hello from resource", Text(read));

        RequestResult prompt = await executor.ExecuteAsync(Context(Make(McpOperation.GetPrompt, "greet", "{\"name\":\"Lan\"}")));
        Assert.True(prompt.IsSuccess, Text(prompt));
        Assert.Contains("Please greet Lan.", Text(prompt));

        RequestResult resources = await executor.ExecuteAsync(Context(Make(McpOperation.ListResources, "")));
        Assert.Contains("test://readme", Text(resources));
        RequestResult prompts = await executor.ExecuteAsync(Context(Make(McpOperation.ListPrompts, "")));
        Assert.Contains("greet", Text(prompts));
    }

    [Fact]
    public async Task Http_ToolThatThrows_IsNotSuccess()
    {
        await using HttpServer server = await HttpServer.StartAsync();
        RequestResult result = await new McpRequestExecutor().ExecuteAsync(Context(new McpRequestItem
        {
            Name = "http", Transport = McpTransportType.Http, Url = server.Url, Operation = McpOperation.CallTool, Target = "fail",
        }));

        Assert.Null(result.Error);
        Assert.False(result.IsSuccess);
        Assert.Equal("Tool error", result.StatusLabel);
    }

    [Fact]
    public async Task Stdio_ListAndCallTool()
    {
        RequestResult list = await new McpRequestExecutor().ExecuteAsync(Context(Stdio(McpOperation.ListTools)));
        Assert.Null(list.Error);
        Assert.Contains("\"add\"", Text(list));

        RequestResult add = await new McpRequestExecutor().ExecuteAsync(Context(Stdio(McpOperation.CallTool, "add", "{\"a\":2,\"b\":40}")));
        Assert.True(add.IsSuccess, Text(add) + add.Error);
        Assert.Contains("42", Text(add));
        Assert.Contains(add.Messages, m => m.Direction == StreamDirection.Info && m.Content.Contains("sample server starting"));
    }

    [Fact]
    public async Task Stdio_MissingCommand_ReturnsError()
    {
        McpRequestItem req = Stdio(McpOperation.ListTools);
        req.Command = "this-command-does-not-exist-trl";
        RequestResult result = await new McpRequestExecutor().ExecuteAsync(Context(req));

        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task InvalidArgumentsJson_ReturnsError()
    {
        await using HttpServer server = await HttpServer.StartAsync();
        RequestResult result = await new McpRequestExecutor().ExecuteAsync(Context(new McpRequestItem
        {
            Name = "http", Transport = McpTransportType.Http, Url = server.Url, Operation = McpOperation.CallTool, Target = "echo", ArgumentsJson = "[1]",
        }));

        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task SendOnDisposedConnection_ReturnsError_InsteadOfThrowing()
    {
        await using HttpServer server = await HttpServer.StartAsync();
        McpRequestItem req = new() { Name = "http", Transport = McpTransportType.Http, Url = server.Url, Operation = McpOperation.CallTool, Target = "slow" };
        McpConnection connection = await McpConnection.ConnectAsync(req, null, null, CancellationToken.None);

        Task<RequestResult> sending = new McpRequestExecutor().ExecuteAsync(Context(req), connection);
        await Task.Delay(300);
        await connection.DisposeAsync();
        RequestResult result = await sending.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.NotNull(result.Error);
    }

    [Fact]
    public void ConnectionKey_ChangesWithConnectionSettings_NotWithOperation()
    {
        McpRequestItem a = Stdio(McpOperation.ListTools);
        McpRequestItem sameConnection = Stdio(McpOperation.CallTool, "echo", "{\"text\":\"x\"}");
        McpRequestItem otherEnv = Stdio(McpOperation.ListTools);
        otherEnv.EnvironmentVariables["TOKEN"] = "new";
        McpRequestItem http1 = new() { Name = "h", Transport = McpTransportType.Http, Url = "http://x/mcp", Headers = { ["Authorization"] = "Bearer 1" } };
        McpRequestItem http2 = (McpRequestItem)http1.Clone();
        http2.Headers["Authorization"] = "Bearer 2";

        Assert.Equal(McpConnection.ConnectionKey(a), McpConnection.ConnectionKey(sameConnection));
        Assert.NotEqual(McpConnection.ConnectionKey(a), McpConnection.ConnectionKey(otherEnv));
        Assert.NotEqual(McpConnection.ConnectionKey(http1), McpConnection.ConnectionKey(http2));
    }
}
