namespace TqkRequestLab.McpHost.Models;

/// <summary>Tạo hoặc sửa environment <see cref="Name"/> (chưa có thì tạo).</summary>
public sealed class EnvironmentUpdate
{
    public required string Name { get; init; }

    /// <summary>Tên mới; null = giữ tên.</summary>
    public string? RenameTo { get; init; }

    public required VariablesUpdate Changes { get; init; }
}
