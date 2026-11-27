namespace TqkRequestLab.Automation.Scripting.Models;

/// <summary>Kết quả chạy một script.</summary>
public class ScriptRunResult
{
    public static readonly ScriptRunResult Empty = new();

    public IReadOnlyList<ScriptTestResult> Tests { get; init; } = [];

    /// <summary>Dòng in bằng <c>console.log</c>.</summary>
    public IReadOnlyList<string> Logs { get; init; } = [];

    /// <summary>Lỗi làm script dừng giữa chừng (cú pháp, ngoại lệ không bắt, quá thời gian/bộ nhớ); null nếu chạy hết.</summary>
    public string? Error { get; init; }
}
