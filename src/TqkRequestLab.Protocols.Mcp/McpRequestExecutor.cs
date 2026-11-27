using System.Diagnostics;
using System.Text;
using ModelContextProtocol;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Protocols.Mcp;

/// <summary>
/// Gửi một <see cref="McpRequestItem"/>: kết nối, làm đúng một <see cref="McpOperation"/>, trả kết quả JSON rồi ngắt.
/// Lỗi giao thức MCP (<see cref="McpException"/>) và tool trả <c>isError</c> đều là kết quả không thành công;
/// <see cref="RequestResult.Error"/> dành cho lỗi không kết nối được hoặc cấu hình sai.
/// </summary>
public sealed class McpRequestExecutor : IRequestExecutor
{
    private readonly HttpClient? _httpClient;

    public McpRequestExecutor()
    {
    }

    /// <param name="httpClient">Dùng chung cho transport http (vd test); executor KHÔNG dispose nó.</param>
    public McpRequestExecutor(HttpClient? httpClient)
    {
        _httpClient = httpClient;
    }

    public string Kind => McpRequestItem.KindName;

    public async Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (context.Request is not McpRequestItem)
            throw new ArgumentException($"Expected {nameof(McpRequestItem)}.", nameof(context));

        Stopwatch sw = Stopwatch.StartNew();
        List<StreamMessage> log = new();
        void Log(StreamDirection direction, string content)
        {
            StreamMessage m = new(sw.Elapsed, direction, content);
            lock (log) log.Add(m);
            context.OnMessage?.Invoke(m);
        }
        List<StreamMessage> Snapshot()
        {
            lock (log) return new List<StreamMessage>(log);
        }

        McpRequestItem request = McpConnection.Resolve(context);
        string requestLine = request.Transport == McpTransportType.Stdio
            ? $"stdio: {request.Command} {string.Join(' ', request.Arguments)} | {request.Operation} {request.Target}".TrimEnd()
            : $"http: {request.Url} | {request.Operation} {request.Target}".TrimEnd();
        try
        {
            await using McpConnection connection = await McpConnection.ConnectAsync(request, context.WorkspaceRoot,
                line => Log(StreamDirection.Info, line), cancellationToken, _httpClient);
            TimeSpan connected = sw.Elapsed;
            Log(StreamDirection.Info, $"Connected: {connection.ServerName} {connection.ServerVersion}".TrimEnd());

            bool toolError = false;
            string json;
            switch (request.Operation)
            {
                case McpOperation.ListTools:
                    json = McpConnection.ToJson(await connection.ListToolsAsync(cancellationToken));
                    break;
                case McpOperation.ListResources:
                    json = McpConnection.ToJson(await connection.ListResourcesAsync(cancellationToken));
                    break;
                case McpOperation.ListPrompts:
                    json = McpConnection.ToJson(await connection.ListPromptsAsync(cancellationToken));
                    break;
                case McpOperation.CallTool:
                    RequireTarget(request);
                    Log(StreamDirection.Sent, request.ArgumentsJson);
                    (json, toolError) = await connection.CallToolAsync(request.Target, request.ArgumentsJson, cancellationToken);
                    break;
                case McpOperation.ReadResource:
                    RequireTarget(request);
                    json = await connection.ReadResourceAsync(request.Target, cancellationToken);
                    break;
                case McpOperation.GetPrompt:
                    RequireTarget(request);
                    Log(StreamDirection.Sent, request.ArgumentsJson);
                    json = await connection.GetPromptAsync(request.Target, request.ArgumentsJson, cancellationToken);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(context), request.Operation, "Unknown MCP operation.");
            }
            Log(StreamDirection.Received, json);
            sw.Stop();
            return new RequestResult
            {
                StatusLabel = toolError ? "Tool error" : "OK",
                IsSuccess = !toolError,
                Body = Encoding.UTF8.GetBytes(json),
                ContentType = "application/json",
                TimeToHeaders = connected,
                Elapsed = sw.Elapsed,
                SentRequestLine = requestLine,
                Messages = Snapshot(),
            };
        }
        catch (McpException ex)
        {
            Log(StreamDirection.Info, ex.Message);
            return new RequestResult
            {
                StatusLabel = ex is McpProtocolException p ? $"MCP {(int)p.ErrorCode}" : "MCP error",
                IsSuccess = false,
                ReasonPhrase = ex.Message,
                Body = Encoding.UTF8.GetBytes(ex.Message),
                ContentType = "text/plain",
                Elapsed = sw.Elapsed,
                SentRequestLine = requestLine,
                Messages = Snapshot(),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new RequestResult { Error = "Cancelled.", Elapsed = sw.Elapsed, SentRequestLine = requestLine, Messages = Snapshot() };
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or HttpRequestException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception or TimeoutException or OperationCanceledException)
        {
            return new RequestResult { Error = ex.Message, Elapsed = sw.Elapsed, SentRequestLine = requestLine, Messages = Snapshot() };
        }
    }

    private static void RequireTarget(McpRequestItem request)
    {
        if (string.IsNullOrWhiteSpace(request.Target))
            throw new ArgumentException(request.Operation == McpOperation.ReadResource ? "Resource URI is empty." : "Name is empty.");
    }
}
