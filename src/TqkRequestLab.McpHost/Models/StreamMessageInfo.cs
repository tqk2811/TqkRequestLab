namespace TqkRequestLab.McpHost.Models;

/// <summary>Một tin trong log stream (gRPC stream, MCP, SSE).</summary>
public record StreamMessageInfo(double OffsetMs, string Direction, string Content);
