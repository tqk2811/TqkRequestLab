namespace TqkRequestLab.McpHost.Models;

/// <summary>Cấu hình lúc bật <see cref="McpHostServer"/>.</summary>
public sealed class McpHostOptions
{
    public const int DefaultPort = 47821;

    /// <summary>Cổng nghe trên 127.0.0.1; 0 = cổng ngẫu nhiên (test).</summary>
    public int Port { get; init; } = DefaultPort;

    /// <summary>Bearer token mọi request phải gửi kèm (<c>Authorization: Bearer ...</c>).</summary>
    public required string Token { get; init; }
}
