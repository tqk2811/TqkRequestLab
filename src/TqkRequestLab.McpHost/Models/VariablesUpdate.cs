namespace TqkRequestLab.McpHost.Models;

/// <summary>Thay đổi một bộ biến: giá trị null = xoá biến, còn lại thêm/ghi đè; biến không nhắc tới giữ nguyên.</summary>
public sealed class VariablesUpdate
{
    public IReadOnlyDictionary<string, string?>? Variables { get; init; }

    /// <summary>Secret ghi vào <c>.secrets.local.yaml</c> (không vào git).</summary>
    public IReadOnlyDictionary<string, string?>? Secrets { get; init; }
}
