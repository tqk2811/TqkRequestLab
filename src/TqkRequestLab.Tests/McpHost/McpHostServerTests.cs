using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using TqkRequestLab.McpHost;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.Tests.McpHost;

/// <summary>Server MCP nhúng chạy thật trên 127.0.0.1 (cổng ngẫu nhiên): chặn khi thiếu/sai token, client MCP của SDK gọi được tool.</summary>
public class McpHostServerTests
{
    private const string Token = "test-token-123";

    private static async Task<McpHostServer> StartAsync(FakeWorkspaceController? controller = null)
    {
        McpHostServer server = new(controller ?? new FakeWorkspaceController(), new FakeChangeApprover(false));
        await server.StartAsync(new McpHostOptions { Port = 0, Token = Token });
        return server;
    }

    private static HttpRequestMessage Initialize(Uri endpoint)
    {
        HttpRequestMessage request = new(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}""",
                Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        return request;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-token")]
    [InlineData("test-token-12")]
    public async Task RequestWithoutValidToken_IsRejected(string? token)
    {
        await using McpHostServer server = await StartAsync();
        using HttpClient http = new();
        using HttpRequestMessage request = Initialize(server.Endpoint!);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using HttpResponseMessage response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RequestWithToken_IsAccepted()
    {
        await using McpHostServer server = await StartAsync();
        using HttpClient http = new();
        using HttpRequestMessage request = Initialize(server.Endpoint!);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);

        using HttpResponseMessage response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("bearer")]
    [InlineData("BEARER")]
    public async Task BearerScheme_IsCaseInsensitive(string scheme)
    {
        await using McpHostServer server = await StartAsync();
        using HttpClient http = new();
        using HttpRequestMessage request = Initialize(server.Endpoint!);
        request.Headers.TryAddWithoutValidation("Authorization", scheme + " " + Token);

        using HttpResponseMessage response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("Host", "evil.example")]
    [InlineData("Host", "127.0.0.1:1")]
    [InlineData("Origin", "https://evil.example")]
    [InlineData("Origin", "null")]
    public async Task ForeignHostOrOrigin_IsForbidden(string header, string value)
    {
        await using McpHostServer server = await StartAsync();
        using HttpClient http = new();
        using HttpRequestMessage request = Initialize(server.Endpoint!);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (header == "Host") request.Headers.Host = value;
        else request.Headers.TryAddWithoutValidation(header, value);

        using HttpResponseMessage response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("localhost", null)]
    [InlineData("127.0.0.1", "http://localhost:5173")]
    public async Task LoopbackHostAndOrigin_AreAccepted(string host, string? origin)
    {
        await using McpHostServer server = await StartAsync();
        using HttpClient http = new();
        using HttpRequestMessage request = Initialize(server.Endpoint!);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        request.Headers.Host = $"{host}:{server.Endpoint!.Port}";
        if (origin is not null) request.Headers.TryAddWithoutValidation("Origin", origin);

        using HttpResponseMessage response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ListensOnLoopbackOnly()
    {
        await using McpHostServer server = await StartAsync();

        Assert.Equal("127.0.0.1", server.Endpoint!.Host);
        Assert.Equal(McpHostServer.EndpointPath, server.Endpoint.AbsolutePath);
    }

    [Fact]
    public async Task McpClient_ListsToolsAndCallsReadTool()
    {
        await using McpHostServer server = await StartAsync();
        HttpClientTransport transport = new(new HttpClientTransportOptions
        {
            Endpoint = server.Endpoint!,
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + Token },
        });
        await using McpClient client = await McpClient.CreateAsync(transport);

        IList<McpClientTool> tools = await client.ListToolsAsync();
        string[] expected =
        [
            "get_workspace_info", "list_tree", "get_request", "list_environments", "get_last_response",
            "send_request", "run_folder",
            "create_request", "update_request", "delete_request", "create_folder", "rename_folder", "delete_folder",
            "upsert_environment", "delete_environment", "update_workspace_variables",
            "import_content", "git_status", "git_diff", "git_commit",
        ];
        Assert.Equal(expected.OrderBy(x => x), tools.Select(t => t.Name).OrderBy(x => x));
        Assert.All(tools, t => Assert.False(string.IsNullOrWhiteSpace(t.Description)));

        CallToolResult result = await client.CallToolAsync("get_workspace_info");
        Assert.NotEqual(true, result.IsError);
        using JsonDocument doc = JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
        Assert.Equal("Fake workspace", doc.RootElement.GetProperty("name").GetString());

        CallToolResult denied = await client.CallToolAsync("delete_request", new Dictionary<string, object?> { ["path"] = "requests/a.req.yaml" });
        Assert.True(denied.IsError);
        Assert.Contains("declined", Assert.IsType<TextContentBlock>(Assert.Single(denied.Content)).Text);
    }

    [Fact]
    public async Task AfterDispose_StartThrows_AndNothingListens()
    {
        McpHostServer server = await StartAsync();
        await server.DisposeAsync();

        Assert.False(server.IsRunning);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => server.StartAsync(new McpHostOptions { Port = 0, Token = Token }));
        Assert.False(server.IsRunning);
    }

    [Fact]
    public async Task PortInUse_ThrowsIOException_AndStopReleasesPort()
    {
        await using McpHostServer first = await StartAsync();
        int port = first.Endpoint!.Port;
        await using McpHostServer second = new(new FakeWorkspaceController(), new FakeChangeApprover(false));

        await Assert.ThrowsAnyAsync<IOException>(() => second.StartAsync(new McpHostOptions { Port = port, Token = Token }));
        Assert.False(second.IsRunning);

        await first.StopAsync();
        await second.StartAsync(new McpHostOptions { Port = port, Token = Token });
        Assert.True(second.IsRunning);
    }

    [Fact]
    public void GenerateToken_IsRandomUrlSafe()
    {
        string a = McpHostServer.GenerateToken();
        string b = McpHostServer.GenerateToken();

        Assert.NotEqual(a, b);
        Assert.True(a.Length >= 40);
        Assert.DoesNotContain(a, c => c is '+' or '/' or '=');
    }
}
