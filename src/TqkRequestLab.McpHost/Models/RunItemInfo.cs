namespace TqkRequestLab.McpHost.Models;

/// <summary>Một request trong lượt chạy folder.</summary>
public sealed class RunItemInfo
{
    /// <summary>Đường hiển thị tính từ folder được chạy.</summary>
    public required string Path { get; init; }

    public required bool Passed { get; init; }

    public string? Status { get; init; }

    public double ElapsedMs { get; init; }

    public string? Error { get; init; }

    public required IReadOnlyList<TestResultInfo> Tests { get; init; }
}
