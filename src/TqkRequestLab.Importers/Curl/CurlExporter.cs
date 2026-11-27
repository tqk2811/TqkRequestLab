using System.Text;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Curl;

/// <summary>Sinh lệnh cURL (quote kiểu bash) từ request; xuất cả collection thì mỗi request một lệnh.</summary>
public class CurlExporter : ICollectionExporter
{
    public string FormatId => CurlImporter.Id;

    public string FileExtension => ".sh";

    public string Write(ImportedCollection collection)
    {
        StringBuilder sb = new();
        foreach ((IReadOnlyList<string> path, HttpRequestItem request) in RequestFlattener.Flatten(collection.Root))
        {
            sb.Append("# ").AppendJoin(" / ", [.. path, request.Name]).Append('\n');
            sb.Append(ToCurl(request)).Append("\n\n");
        }
        return sb.ToString();
    }

    /// <summary>Một lệnh cURL nhiều dòng (nối bằng <c>\</c>). Request nên được thay biến trước nếu muốn chạy ngay.</summary>
    public string ToCurl(HttpRequestItem request)
    {
        List<string> parts = new() { "curl" };
        string method = request.Method.Trim().ToUpperInvariant();
        bool hasBody = request.Body.Type != BodyType.None;
        if (!(method == "GET" && !hasBody) && !(method == "POST" && hasBody))
            parts.Add("-X " + method);

        HttpRequestItem effective = request;
        if (request.Auth.Type == AuthType.Basic)
        {
            parts.Add("-u " + Quote($"{request.Auth.Username}:{request.Auth.Password}"));
            effective = (HttpRequestItem)request.Clone();
            effective.Auth = new AuthSettings { Type = AuthType.None };
        }
        effective = RequestFlattener.ApplyAuth(effective);
        parts.Insert(1, Quote(effective.Url));

        foreach ((string name, string value) in effective.Headers)
            parts.Add("-H " + Quote($"{name}: {value}"));
        if (hasBody)
        {
            string? ct = BodyHelper.FindHeader(effective.Headers, "Content-Type");
            string? defaultCt = BodyHelper.DefaultContentType(effective.Body.Type);
            if (ct is null && defaultCt is not null && effective.Body.Type != BodyType.FormUrlEncoded)
                parts.Add("-H " + Quote("Content-Type: " + defaultCt));
            parts.Add("--data-raw " + Quote(BodyHelper.ToWireText(effective.Body) ?? string.Empty));
        }
        return string.Join(" \\\n  ", parts);
    }

    /// <summary>Quote kiểu bash: bọc nháy đơn, nháy đơn bên trong thành <c>'\''</c>.</summary>
    public static string Quote(string value)
    {
        if (value.Length > 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || "-_./:=@%+,".Contains(c)))
            return value;
        return "'" + value.Replace("'", "'\\''") + "'";
    }
}
