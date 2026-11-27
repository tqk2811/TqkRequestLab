namespace TqkRequestLab.Automation.Runner.Models;

/// <summary>Tổng kết một lượt chạy collection/folder.</summary>
public class CollectionRunSummary
{
    public required string Name { get; init; }

    public required IReadOnlyList<CollectionRunItem> Items { get; init; }

    /// <summary>Bị dừng (huỷ hoặc dừng ở lỗi đầu tiên) trước khi chạy hết.</summary>
    public bool Stopped { get; init; }

    public TimeSpan Elapsed { get; init; }

    public int PassedCount => Items.Count(i => i.Passed);

    public int FailedCount => Items.Count - PassedCount;

    public int TestCount => Items.Sum(i => i.Run.Tests.Count);

    public int FailedTestCount => Items.Sum(i => i.Run.Tests.Count(t => !t.Passed));

    public bool Success => !Stopped && FailedCount == 0;
}
