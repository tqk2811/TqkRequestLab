namespace TqkRequestLab.McpHost.Models;

/// <summary>Trạng thái git của workspace.</summary>
public sealed class GitStatusInfo
{
    public string? Branch { get; init; }

    public int? Ahead { get; init; }

    public int? Behind { get; init; }

    public required IReadOnlyList<GitChangeInfo> Changes { get; init; }
}
