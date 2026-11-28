namespace TqkRequestLab.McpHost.Models;

/// <summary>Thông tin chung của workspace đang mở.</summary>
public sealed class WorkspaceInfo
{
    public required string RootPath { get; init; }

    public required string Name { get; init; }

    public required int RequestCount { get; init; }

    public required IReadOnlyList<string> Environments { get; init; }

    /// <summary>Environment đang chọn trên giao diện; null = không dùng environment.</summary>
    public string? SelectedEnvironment { get; init; }

    /// <summary>Request đang mở trong editor (đường dẫn tương đối workspace).</summary>
    public string? OpenRequest { get; init; }

    public required IReadOnlyList<string> LoadErrors { get; init; }
}
