namespace TqkRequestLab.Automation.Scripting.Models;

/// <summary>Giới hạn cho mỗi lần chạy script, để script lỗi (vòng lặp vô tận, cấp phát lớn) không treo app.</summary>
public class ScriptEngineOptions
{
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(5);

    public long MemoryLimitBytes { get; init; } = 64L * 1024 * 1024;

    public int MaxStatements { get; init; } = 5_000_000;

    public int RecursionLimit { get; init; } = 256;
}
