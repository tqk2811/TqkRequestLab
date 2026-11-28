namespace TqkRequestLab.McpHost.Models;

/// <summary>Một nút trong cây request: folder (có <see cref="Children"/>) hoặc request.</summary>
public sealed class TreeNodeInfo
{
    /// <summary><c>folder</c> hoặc <c>request</c>.</summary>
    public required string Type { get; init; }

    /// <summary>Đường dẫn tương đối gốc workspace, phân cách <c>/</c>.</summary>
    public required string Path { get; init; }

    public required string Name { get; init; }

    /// <summary>Loại request (<c>http</c>, <c>grpc</c>...); null với folder.</summary>
    public string? Kind { get; init; }

    public string? Method { get; init; }

    public string? Url { get; init; }

    /// <summary>Nút con của folder; null với request hoặc khi đã chạm giới hạn độ sâu.</summary>
    public IReadOnlyList<TreeNodeInfo>? Children { get; init; }
}
