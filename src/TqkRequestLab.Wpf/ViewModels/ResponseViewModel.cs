using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Scripting.Models;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Kết quả hiển thị ở khung phải (bất biến, tạo mới mỗi lần gửi).</summary>
public class ResponseViewModel
{
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public ResponseViewModel(RequestResult result)
    {
        Result = result;
        BodyText = FormatBody(result);
    }

    /// <summary>Kèm kết quả script (tab Tests).</summary>
    public ResponseViewModel(RequestRunResult run)
        : this(run.Result)
    {
        Tests = run.Tests;
        List<string> lines = new();
        if (run.PreRequest.Error is not null) lines.Add("[pre-request] " + run.PreRequest.Error);
        lines.AddRange(run.PreRequest.Logs.Select(l => "[pre-request] " + l));
        if (run.Test.Error is not null) lines.Add("[test] " + run.Test.Error);
        lines.AddRange(run.Test.Logs.Select(l => "[test] " + l));
        ScriptOutput = string.Join(Environment.NewLine, lines);
    }

    public RequestResult Result { get; }

    public IReadOnlyList<ScriptTestResult> Tests { get; } = [];

    public bool HasTests => Tests.Count > 0 || ScriptOutput.Length > 0;

    /// <summary>Vd <c>2/3</c>; trống khi không có test.</summary>
    public string TestSummary => Tests.Count == 0 ? string.Empty : $"{Tests.Count(t => t.Passed)}/{Tests.Count}";

    /// <summary>Tiêu đề tab Tests kèm số test đạt, vd <c>Tests 2/3</c>.</summary>
    public string TestsHeader => Localization.LocalizationManager.Instance["Tab.Tests"] + (Tests.Count == 0 ? string.Empty : " " + TestSummary);

    /// <summary>Lỗi script và dòng <c>console.log</c>.</summary>
    public string ScriptOutput { get; } = string.Empty;

    /// <summary>Có <see cref="RequestResult.StatusLabel"/> (gRPC, MCP) thì hiện nhãn đó, không thì "mã + reason" của HTTP.</summary>
    public string StatusText => Result.Error is not null
        ? Localization.LocalizationManager.Instance["Response.Error"]
        : Result.StatusLabel ?? $"{Result.StatusCode} {Result.ReasonPhrase}";

    public bool IsSuccess => Result.IsSuccess;

    public bool IsError => Result.Error is not null || (Result.StatusLabel is not null ? !Result.IsSuccess : Result.StatusCode >= 400);

    public IReadOnlyList<ResponseHeader> Trailers => Result.Trailers;

    public bool HasTrailers => Result.Trailers.Count > 0;

    public string TimeText => Result.Elapsed.TotalMilliseconds < 1000
        ? $"{Result.Elapsed.TotalMilliseconds:0} ms"
        : $"{Result.Elapsed.TotalSeconds:0.00} s";

    public string SizeText => FormatSize(Result.Body.LongLength);

    public string? Error => Result.Error;

    public string? RequestLine => Result.SentRequestLine;

    public IReadOnlyList<ResponseHeader> Headers => Result.Headers;

    public string BodyText { get; }

    public bool IsJson => Result.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true;

    private static string FormatBody(RequestResult r)
    {
        if (r.Error is not null) return r.Error;
        if (r.Body.Length == 0) return string.Empty;
        string text = Encoding.UTF8.GetString(r.Body);
        if (r.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) != true) return text;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(text);
            return JsonSerializer.Serialize(doc.RootElement, _indented);
        }
        catch (JsonException)
        {
            return text;
        }
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.0} KB",
        _ => $"{bytes / 1024.0 / 1024.0:0.0} MB",
    };
}
