using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Protocols.Mcp.Models;

namespace TqkRequestLab.Protocols.Mcp;

/// <summary>
/// Một phiên kết nối tới MCP server (SDK chính thức <c>ModelContextProtocol</c>), dùng cho cả executor (một lượt)
/// lẫn giao diện (giữ kết nối để duyệt tools/resources/prompts). Sở hữu và dispose <see cref="McpClient"/>,
/// tức là cũng dừng tiến trình server khi transport là stdio.
/// </summary>
public sealed class McpConnection : IAsyncDisposable
{
    private static readonly JsonSerializerOptions _pretty = new(McpJsonUtilities.DefaultOptions)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly McpClient _client;

    private McpConnection(McpClient client)
    {
        _client = client;
    }

    public string? ServerName => _client.ServerInfo?.Name;

    public string? ServerVersion => _client.ServerInfo?.Version;

    public string? Instructions => _client.ServerInstructions;

    /// <param name="request">Request đã thay biến (xem <see cref="Resolve"/>).</param>
    /// <param name="workspaceRoot">Thư mục gốc để hiểu <see cref="McpRequestItem.WorkingDirectory"/> tương đối.</param>
    /// <param name="log">Nhận dòng stderr của server stdio; có thể gọi từ thread bất kỳ.</param>
    /// <param name="httpClient">HttpClient dùng chung (vd test); KHÔNG bị dispose. null thì transport tự tạo.</param>
    public static async Task<McpConnection> ConnectAsync(McpRequestItem request, string? workspaceRoot, Action<string>? log,
        CancellationToken cancellationToken, HttpClient? httpClient = null)
    {
        IClientTransport transport = request.Transport switch
        {
            McpTransportType.Stdio => CreateStdio(request, workspaceRoot, log),
            _ => CreateHttp(request, httpClient),
        };
        McpClientOptions options = new()
        {
            ClientInfo = new Implementation { Name = "TqkRequestLab", Version = typeof(McpConnection).Assembly.GetName().Version?.ToString() ?? "1.0" },
            InitializationTimeout = TimeSpan.FromSeconds(30),
        };
        McpClient client = await McpClient.CreateAsync(transport, options, cancellationToken: cancellationToken);
        return new McpConnection(client);
    }

    private static StdioClientTransport CreateStdio(McpRequestItem request, string? workspaceRoot, Action<string>? log)
    {
        if (string.IsNullOrWhiteSpace(request.Command)) throw new ArgumentException("Command is empty.");
        string? workDir = string.IsNullOrWhiteSpace(request.WorkingDirectory)
            ? workspaceRoot
            : Path.IsPathRooted(request.WorkingDirectory) || workspaceRoot is null
                ? request.WorkingDirectory
                : Path.Combine(workspaceRoot, request.WorkingDirectory);
        StdioClientTransportOptions options = new()
        {
            Name = request.Name,
            Command = request.Command,
            Arguments = request.Arguments.ToList(),
            WorkingDirectory = workDir,
            EnvironmentVariables = request.EnvironmentVariables.ToDictionary(x => x.Key, x => (string?)x.Value),
            StandardErrorLines = log is null ? null : line => log(line),
        };
        return new StdioClientTransport(options);
    }

    private static HttpClientTransport CreateHttp(McpRequestItem request, HttpClient? httpClient)
    {
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out Uri? endpoint) || endpoint.Scheme is not ("http" or "https"))
            throw new ArgumentException($"Invalid MCP endpoint URL '{request.Url}'.");
        HttpClientTransportOptions options = new()
        {
            Name = request.Name,
            Endpoint = endpoint,
            TransportMode = HttpTransportMode.AutoDetect,
            AdditionalHeaders = request.Headers.Where(h => !string.IsNullOrWhiteSpace(h.Key)).ToDictionary(h => h.Key.Trim(), h => h.Value),
        };
        return httpClient is null ? new HttpClientTransport(options) : new HttpClientTransport(options, httpClient, ownsHttpClient: false);
    }

    public async Task<IReadOnlyList<McpToolInfo>> ListToolsAsync(CancellationToken cancellationToken)
    {
        IList<McpClientTool> tools = await _client.ListToolsAsync(cancellationToken: cancellationToken);
        return tools.Select(t => new McpToolInfo(t.Name, t.Title, t.Description, t.JsonSchema.Clone())).ToList();
    }

    public async Task<IReadOnlyList<McpResourceInfo>> ListResourcesAsync(CancellationToken cancellationToken)
    {
        if (_client.ServerCapabilities?.Resources is null) return [];
        IList<McpClientResource> list = await _client.ListResourcesAsync(cancellationToken: cancellationToken);
        return list.Select(r => new McpResourceInfo(r.Uri, r.Name, r.Description, r.MimeType)).ToList();
    }

    public async Task<IReadOnlyList<McpPromptInfo>> ListPromptsAsync(CancellationToken cancellationToken)
    {
        if (_client.ServerCapabilities?.Prompts is null) return [];
        IList<McpClientPrompt> list = await _client.ListPromptsAsync(cancellationToken: cancellationToken);
        return list.Select(p => new McpPromptInfo(p.Name, p.Description,
            (p.ProtocolPrompt.Arguments ?? []).Select(a => new McpPromptArgumentInfo(a.Name, a.Description, a.Required == true)).ToList())).ToList();
    }

    public bool SupportsTools => _client.ServerCapabilities?.Tools is not null;

    /// <returns>JSON của kết quả và cờ lỗi của tool (<c>isError</c>).</returns>
    public async Task<(string Json, bool IsError)> CallToolAsync(string name, string argumentsJson, CancellationToken cancellationToken)
    {
        CallToolResult result = await _client.CallToolAsync(name, ParseArguments(argumentsJson), cancellationToken: cancellationToken);
        return (JsonSerializer.Serialize(result, _pretty), result.IsError == true);
    }

    public async Task<string> ReadResourceAsync(string uri, CancellationToken cancellationToken)
    {
        ReadResourceResult result = await _client.ReadResourceAsync(uri, cancellationToken: cancellationToken);
        return JsonSerializer.Serialize(result, _pretty);
    }

    public async Task<string> GetPromptAsync(string name, string argumentsJson, CancellationToken cancellationToken)
    {
        GetPromptResult result = await _client.GetPromptAsync(name, ParseArguments(argumentsJson), cancellationToken: cancellationToken);
        return JsonSerializer.Serialize(result, _pretty);
    }

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, _pretty);

    /// <summary>Object JSON thành từ điển đối số; chuỗi rỗng là không có đối số.</summary>
    /// <exception cref="ArgumentException">JSON sai hoặc không phải object.</exception>
    public static IReadOnlyDictionary<string, object?> ParseArguments(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, object?>();
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Arguments must be a JSON object.");
            return doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone());
        }
        catch (JsonException ex)
        {
            throw new ArgumentException("Invalid arguments JSON: " + ex.Message, ex);
        }
    }

    /// <summary>Bản sao đã thay biến ở mọi chuỗi người dùng nhập.</summary>
    public static McpRequestItem Resolve(RequestExecutionContext context)
    {
        McpRequestItem source = (McpRequestItem)context.Request;
        McpRequestItem r = (McpRequestItem)source.Clone();
        IVariableResolver v = context.Variables;
        r.Command = v.Resolve(source.Command).Trim();
        r.Arguments = source.Arguments.Select(x => v.Resolve(x)).ToList();
        r.WorkingDirectory = string.IsNullOrWhiteSpace(source.WorkingDirectory) ? null : v.Resolve(source.WorkingDirectory).Trim();
        r.EnvironmentVariables = source.EnvironmentVariables.ToDictionary(x => x.Key, x => v.Resolve(x.Value));
        r.Url = v.Resolve(source.Url).Trim();
        r.Headers = source.Headers.ToDictionary(x => v.Resolve(x.Key), x => v.Resolve(x.Value));
        r.Target = v.Resolve(source.Target).Trim();
        r.ArgumentsJson = v.Resolve(source.ArgumentsJson);
        return r;
    }

    /// <summary>
    /// Khoá so sánh cấu hình kết nối của một request đã thay biến (transport, lệnh, đối số, thư mục, biến môi trường, url, header).
    /// Hai request cùng khoá dùng chung được một kết nối; thao tác/đích/đối số tool không tính.
    /// </summary>
    public static string ConnectionKey(McpRequestItem resolved)
    {
        static string Dict(Dictionary<string, string> d)
            => string.Join("\u0001", d.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value));
        return resolved.Transport == McpTransportType.Stdio
            ? string.Join("\u0000", "stdio", resolved.Command, string.Join("\u0001", resolved.Arguments), resolved.WorkingDirectory ?? "", Dict(resolved.EnvironmentVariables))
            : string.Join("\u0000", "http", resolved.Url, Dict(resolved.Headers));
    }

    public ValueTask DisposeAsync() => _client.DisposeAsync();
}
