using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Storage.Models;

/// <summary>Trạng thái mới của một environment khi lưu từ cửa sổ sửa biến.</summary>
public sealed class EnvironmentEdit
{
    /// <summary>Environment đã có trên đĩa; null nếu là environment mới.</summary>
    public EnvironmentSettings? Existing { get; init; }

    public required string Name { get; init; }

    public required Dictionary<string, string> Variables { get; init; }

    /// <summary>Secret riêng của environment (ghi vào <c>.secrets.local.yaml</c> theo <see cref="Name"/>).</summary>
    public required Dictionary<string, string> Secrets { get; init; }
}
