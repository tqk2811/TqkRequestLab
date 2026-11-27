namespace TqkRequestLab.Protocols.Mcp.Models;

/// <summary>Prompt do MCP server công bố, kèm danh sách đối số.</summary>
public record McpPromptInfo(string Name, string? Description, IReadOnlyList<McpPromptArgumentInfo> Arguments);
