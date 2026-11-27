namespace TqkRequestLab.Automation.Scripting.Models;

/// <summary>Kết quả một lần gọi <c>trl.test(name, fn)</c>.</summary>
/// <param name="Error">Lời báo lỗi khi <paramref name="Passed"/> = false.</param>
public record ScriptTestResult(string Name, bool Passed, string? Error = null);
