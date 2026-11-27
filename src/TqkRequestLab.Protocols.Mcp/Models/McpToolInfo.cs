using System.Text.Json;

namespace TqkRequestLab.Protocols.Mcp.Models;

/// <summary>Tool của MCP server; <paramref name="InputSchema"/> là JSON Schema của đối số.</summary>
public record McpToolInfo(string Name, string? Title, string? Description, JsonElement InputSchema);
