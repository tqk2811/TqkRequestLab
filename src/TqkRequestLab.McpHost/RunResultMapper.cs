using System.Globalization;
using System.Text;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.Core.Models;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost;

/// <summary>Đổi kết quả gửi/chạy folder thành model trả cho AI; body và log stream dài bị cắt để không tràn ngữ cảnh.</summary>
public class RunResultMapper
{
    public const int DefaultMaxBodyChars = 20000;
    private const int MaxMessages = 100;
    private const int MaxMessageChars = 2000;

    private static readonly UTF8Encoding _strictUtf8 = new(false, true);

    private readonly int _maxBodyChars;

    /// <param name="maxBodyChars">Số ký tự body tối đa trả về; &lt;= 0 thì dùng <see cref="DefaultMaxBodyChars"/>.</param>
    public RunResultMapper(int maxBodyChars)
    {
        _maxBodyChars = maxBodyChars <= 0 ? DefaultMaxBodyChars : maxBodyChars;
    }

    public ResponseInfo ToResponse(RequestRunResult run)
    {
        RequestResult r = run.Result;
        (string? body, string? note) = DecodeBody(r.Body);
        List<string> logs = run.PreRequest.Logs.Concat(run.Test.Logs).ToList();
        return new ResponseInfo
        {
            StatusCode = r.StatusCode,
            Status = StatusText(r),
            Passed = run.Passed,
            Error = r.Error,
            ElapsedMs = Math.Round(r.Elapsed.TotalMilliseconds, 1),
            ContentType = r.ContentType,
            Headers = r.Headers.Select(h => new HeaderInfo(h.Name, h.Value)).ToList(),
            Trailers = r.Trailers.Count == 0 ? null : r.Trailers.Select(h => new HeaderInfo(h.Name, h.Value)).ToList(),
            Body = body,
            BodyBytes = r.Body.Length,
            BodyNote = note,
            Messages = r.Messages.Count == 0 ? null : r.Messages.Take(MaxMessages).Select(ToMessage).ToList(),
            PreRequestScriptError = run.PreRequest.Error,
            TestScriptError = run.Test.Error,
            Tests = run.Tests.Select(t => new TestResultInfo(t.Name, t.Passed, t.Error)).ToList(),
            ScriptLogs = logs.Count == 0 ? null : logs,
        };
    }

    public static RunSummaryInfo ToSummary(CollectionRunSummary summary) => new()
    {
        Name = summary.Name,
        Passed = summary.PassedCount,
        Failed = summary.FailedCount,
        Tests = summary.TestCount,
        FailedTests = summary.FailedTestCount,
        Stopped = summary.Stopped,
        ElapsedSeconds = Math.Round(summary.Elapsed.TotalSeconds, 2),
        Items = summary.Items.Select(i => new RunItemInfo
        {
            Path = i.Path,
            Passed = i.Passed,
            Status = StatusText(i.Run.Result),
            ElapsedMs = Math.Round(i.Elapsed.TotalMilliseconds, 1),
            Error = i.Run.Result.Error ?? i.Run.PreRequest.Error ?? i.Run.Test.Error,
            Tests = i.Run.Tests.Select(t => new TestResultInfo(t.Name, t.Passed, t.Error)).ToList(),
        }).ToList(),
    };

    private static string? StatusText(RequestResult r)
        => r.StatusLabel
           ?? (r.StatusCode is { } code ? $"{code.ToString(CultureInfo.InvariantCulture)} {r.ReasonPhrase}".TrimEnd() : null);

    private (string? Body, string? Note) DecodeBody(byte[] bytes)
    {
        if (bytes.Length == 0) return (null, null);
        string text;
        try
        {
            text = _strictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return (null, $"Binary body ({bytes.Length} bytes) omitted.");
        }
        if (text.Length <= _maxBodyChars) return (text, null);
        return (text[.._maxBodyChars], $"Body truncated to {_maxBodyChars} of {text.Length} characters; pass a larger max_body_chars to see more.");
    }

    private static StreamMessageInfo ToMessage(StreamMessage m) => new(
        Math.Round(m.Offset.TotalMilliseconds, 1),
        m.Direction.ToString().ToLowerInvariant(),
        m.Content.Length <= MaxMessageChars ? m.Content : m.Content[..MaxMessageChars] + "…");
}
