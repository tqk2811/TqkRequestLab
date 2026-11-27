namespace TqkRequestLab.Core.Enums;

/// <summary>Kiểu kết nối tới MCP server.</summary>
public enum McpTransportType
{
    /// <summary>Chạy tiến trình con, nói chuyện qua stdin/stdout.</summary>
    Stdio,

    /// <summary>Streamable HTTP (tự lùi về SSE nếu server cũ).</summary>
    Http,
}
