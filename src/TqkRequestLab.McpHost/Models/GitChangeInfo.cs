namespace TqkRequestLab.McpHost.Models;

/// <summary>Một file thay đổi so với HEAD; <see cref="Path"/> tương đối gốc repo.</summary>
public record GitChangeInfo(string Path, string Kind);
