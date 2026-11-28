namespace TqkRequestLab.McpHost.Models;

/// <summary>Một environment: biến thường kèm giá trị, secret chỉ có tên (giá trị không bao giờ trả ra).</summary>
public sealed class EnvironmentInfo
{
    public required string Name { get; init; }

    public required IReadOnlyDictionary<string, string> Variables { get; init; }

    public required IReadOnlyList<string> SecretNames { get; init; }
}
