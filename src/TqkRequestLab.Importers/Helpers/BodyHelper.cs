using System.Net;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Importers.Helpers;

/// <summary>Chuyển body giữa dạng của app và dạng của các định dạng ngoài.</summary>
public static class BodyHelper
{
    /// <summary>Đoán kiểu body theo Content-Type (ưu tiên) rồi theo nội dung.</summary>
    public static BodyType GuessType(string? contentType, string? content)
    {
        string ct = contentType?.ToLowerInvariant() ?? string.Empty;
        if (ct.Contains("json")) return BodyType.Json;
        if (ct.Contains("xml")) return BodyType.Xml;
        if (ct.Contains("x-www-form-urlencoded")) return BodyType.FormUrlEncoded;
        if (ct.Length > 0) return BodyType.Text;

        string trimmed = content?.TrimStart() ?? string.Empty;
        if (trimmed.StartsWith('{') || trimmed.StartsWith('[')) return BodyType.Json;
        if (trimmed.StartsWith('<')) return BodyType.Xml;
        return BodyType.Text;
    }

    /// <summary>MIME mặc định của từng kiểu body (null với <see cref="BodyType.None"/>).</summary>
    public static string? DefaultContentType(BodyType type) => type switch
    {
        BodyType.Json => "application/json",
        BodyType.Xml => "application/xml",
        BodyType.FormUrlEncoded => "application/x-www-form-urlencoded",
        BodyType.Text => "text/plain",
        _ => null,
    };

    /// <summary><c>a=1&amp;b=x%20y</c> thành các dòng <c>key=value</c> đã giải mã (dạng lưu của app).</summary>
    public static string UrlEncodedToLines(string encoded)
        => string.Join("\n", encoded.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair =>
        {
            int eq = pair.IndexOf('=');
            return eq < 0
                ? WebUtility.UrlDecode(pair)
                : WebUtility.UrlDecode(pair[..eq]) + "=" + WebUtility.UrlDecode(pair[(eq + 1)..]);
        }));

    /// <summary>Tách các dòng <c>key=value</c> của body form.</summary>
    public static IEnumerable<KeyValuePair<string, string>> ParseLines(string? lines)
    {
        foreach (string line in (lines ?? string.Empty).Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (trimmed.Length == 0) continue;
            int eq = trimmed.IndexOf('=');
            yield return eq < 0 ? new(trimmed, string.Empty) : new(trimmed[..eq], trimmed[(eq + 1)..]);
        }
    }

    public static string LinesFromPairs(IEnumerable<KeyValuePair<string, string>> pairs)
        => string.Join("\n", pairs.Select(p => p.Key + "=" + p.Value));

    /// <summary>Các dòng <c>key=value</c> thành chuỗi url-encoded (giữ nguyên <c>{{var}}</c>).</summary>
    public static string LinesToUrlEncoded(string? lines)
        => string.Join("&", ParseLines(lines).Select(p => Encode(p.Key) + "=" + Encode(p.Value)));

    private static string Encode(string value)
    {
        // Không mã hoá phần biến {{...}} để người dùng còn đọc được.
        System.Text.StringBuilder sb = new();
        int i = 0;
        while (i < value.Length)
        {
            int open = value.IndexOf("{{", i, StringComparison.Ordinal);
            int close = open < 0 ? -1 : value.IndexOf("}}", open + 2, StringComparison.Ordinal);
            if (open < 0 || close < 0)
            {
                sb.Append(Uri.EscapeDataString(value[i..]));
                break;
            }
            sb.Append(Uri.EscapeDataString(value[i..open])).Append(value, open, close + 2 - open);
            i = close + 2;
        }
        return sb.ToString();
    }

    /// <summary>Body văn bản sẽ gửi đi (form đã mã hoá); null khi không có body.</summary>
    public static string? ToWireText(RequestBody body) => body.Type switch
    {
        BodyType.None => null,
        BodyType.FormUrlEncoded => LinesToUrlEncoded(body.Content),
        _ => body.Content ?? string.Empty,
    };

    /// <summary>Lấy Content-Type trong header (không phân biệt hoa thường).</summary>
    public static string? FindHeader(IReadOnlyDictionary<string, string> headers, string name)
        => headers.FirstOrDefault(h => string.Equals(h.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>Dựng body từ văn bản thô kèm Content-Type.</summary>
    public static RequestBody FromWire(string? contentType, string? text)
    {
        if (string.IsNullOrEmpty(text)) return new RequestBody();
        BodyType type = GuessType(contentType, text);
        return new RequestBody
        {
            Type = type,
            Content = type == BodyType.FormUrlEncoded ? UrlEncodedToLines(text) : text,
        };
    }
}
