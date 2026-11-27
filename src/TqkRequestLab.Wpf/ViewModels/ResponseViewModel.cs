using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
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

    public RequestResult Result { get; }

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
