using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Protocols.Grpc;
using TqkRequestLab.Protocols.Http;
using TqkRequestLab.Protocols.Http.GraphQl;
using TqkRequestLab.Protocols.Http.Sse;
using TqkRequestLab.Protocols.Mcp;
using TqkRequestLab.Protocols.WebSocket;

namespace TqkRequestLab.Cli;

/// <summary>Mọi executor của CLI theo kind. Sở hữu và dispose các executor tự tạo.</summary>
internal sealed class ExecutorSet : IDisposable
{
    private readonly HttpRequestExecutor _http = new();
    private readonly SseRequestExecutor _sse = new();
    private readonly Dictionary<string, IRequestExecutor> _byKind;

    public ExecutorSet()
    {
        IRequestExecutor[] all =
        [
            _http,
            _sse,
            new GraphQlRequestExecutor(_http),
            new GrpcRequestExecutor(),
            new McpRequestExecutor(),
            new WebSocketRequestExecutor(),
        ];
        _byKind = all.ToDictionary(e => e.Kind, StringComparer.Ordinal);
    }

    public IRequestExecutor? For(RequestItem request) => _byKind.GetValueOrDefault(request.Kind);

    public void Dispose()
    {
        _http.Dispose();
        _sse.Dispose();
    }
}
