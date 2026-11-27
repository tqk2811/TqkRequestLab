using TqkRequestLab.Automation.Scripting.Models;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Automation.Models;

/// <summary>Kết quả gửi một request qua <see cref="RequestPipeline"/>: response kèm kết quả script.</summary>
public class RequestRunResult
{
    public required RequestResult Result { get; init; }

    public ScriptRunResult PreRequest { get; init; } = ScriptRunResult.Empty;

    public ScriptRunResult Test { get; init; } = ScriptRunResult.Empty;

    public IReadOnlyList<ScriptTestResult> Tests => Test.Tests;

    /// <summary>Gửi được (không lỗi kết nối/auth), không script nào lỗi và mọi test đạt. Mã HTTP lỗi tự nó không tính là fail.</summary>
    public bool Passed => Result.Error is null && PreRequest.Error is null && Test.Error is null && Tests.All(t => t.Passed);
}
