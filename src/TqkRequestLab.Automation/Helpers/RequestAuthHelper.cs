using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Automation.Helpers;

/// <summary>Lấy phần auth của các kind request có auth kiểu HTTP (HTTP, GraphQL, SSE, WebSocket).</summary>
public static class RequestAuthHelper
{
    /// <returns>null với kind không có auth (gRPC, MCP).</returns>
    public static AuthSettings? GetAuth(RequestItem request) => request switch
    {
        HttpRequestItem h => h.Auth,
        GraphQlRequestItem g => g.Auth,
        SseRequestItem s => s.Auth,
        WebSocketRequestItem w => w.Auth,
        _ => null,
    };
}
