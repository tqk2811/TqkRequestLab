namespace TqkRequestLab.McpHost.Models;

/// <summary>Tổng kết lượt chạy folder/collection.</summary>
public sealed class RunSummaryInfo
{
    public required string Name { get; init; }

    public required int Passed { get; init; }

    public required int Failed { get; init; }

    public required int Tests { get; init; }

    public required int FailedTests { get; init; }

    public required bool Stopped { get; init; }

    public required double ElapsedSeconds { get; init; }

    public required IReadOnlyList<RunItemInfo> Items { get; init; }
}
