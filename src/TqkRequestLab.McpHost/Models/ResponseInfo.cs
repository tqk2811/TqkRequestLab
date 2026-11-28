namespace TqkRequestLab.McpHost.Models;

/// <summary>Response của một lần gửi, kèm kết quả script/test; body dài bị cắt.</summary>
public sealed class ResponseInfo
{
    public int? StatusCode { get; init; }

    public string? Status { get; init; }

    public bool Passed { get; init; }

    public string? Error { get; init; }

    public double ElapsedMs { get; init; }

    public string? ContentType { get; init; }

    public required IReadOnlyList<HeaderInfo> Headers { get; init; }

    public IReadOnlyList<HeaderInfo>? Trailers { get; init; }

    public string? Body { get; init; }

    public int BodyBytes { get; init; }

    /// <summary>Ghi chú khi body bị cắt hoặc là dữ liệu nhị phân.</summary>
    public string? BodyNote { get; init; }

    public IReadOnlyList<StreamMessageInfo>? Messages { get; init; }

    public string? PreRequestScriptError { get; init; }

    public string? TestScriptError { get; init; }

    public required IReadOnlyList<TestResultInfo> Tests { get; init; }

    public IReadOnlyList<string>? ScriptLogs { get; init; }
}
