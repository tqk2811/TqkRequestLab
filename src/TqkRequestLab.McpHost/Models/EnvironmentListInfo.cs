namespace TqkRequestLab.McpHost.Models;

/// <summary>Biến cấp workspace và mọi environment.</summary>
public sealed class EnvironmentListInfo
{
    public required IReadOnlyDictionary<string, string> WorkspaceVariables { get; init; }

    public required IReadOnlyList<string> WorkspaceSecretNames { get; init; }

    public required IReadOnlyList<EnvironmentInfo> Environments { get; init; }

    public string? SelectedEnvironment { get; init; }
}
