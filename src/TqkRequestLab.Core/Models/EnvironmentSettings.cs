namespace TqkRequestLab.Core.Models;

/// <summary>Một file trong <c>environments/</c>.</summary>
public class EnvironmentSettings
{
    public required string Name { get; set; }

    public Dictionary<string, string> Variables { get; set; } = new();

    /// <summary>
    /// File đã nạp/ghi environment này; null với environment mới chưa lưu.
    /// Giữ lại để lưu đúng file cũ dù tên không khớp tên file (vd <c>staging.yaml</c> có <c>name: Prod</c>).
    /// </summary>
    public string? FilePath { get; set; }
}
