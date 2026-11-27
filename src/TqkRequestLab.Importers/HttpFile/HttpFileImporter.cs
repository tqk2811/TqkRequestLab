using System.Text.RegularExpressions;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Curl;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.HttpFile;

/// <summary>
/// Đọc file <c>.http</c>/<c>.rest</c> (VS Code REST Client, JetBrains HTTP Client, Visual Studio):
/// request ngăn bằng <c>###</c>, biến file <c>@name = value</c> thành biến của folder.
/// </summary>
public partial class HttpFileImporter : ICollectionImporter
{
    public const string Id = "http";

    [GeneratedRegex(@"^(GET|POST|PUT|PATCH|DELETE|HEAD|OPTIONS|TRACE|CONNECT)\s+(\S.*?)(\s+HTTP/[\d.]+)?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex RequestLineRegex();

    [GeneratedRegex(@"^@([\w.\-]+)\s*=\s*(.*)$")]
    private static partial Regex VariableRegex();

    [GeneratedRegex(@"^(#|//)\s*@name\s+(.+)$")]
    private static partial Regex NameDirectiveRegex();

    public string FormatId => Id;

    public bool CanRead(string content)
    {
        foreach (string raw in content.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('@')) continue;
            if (line.StartsWith("###", StringComparison.Ordinal)) return true;
            if (line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal)) continue;
            return RequestLineRegex().IsMatch(line);
        }
        return false;
    }

    public ImportedCollection Read(string content, string? sourceName = null)
    {
        ImportedCollection collection = ImportedCollection.Create(sourceName ?? "HTTP file");
        List<List<string>> blocks = SplitBlocks(content.Replace("\r\n", "\n").Split('\n'), out List<string?> names, collection.Root.Settings.Variables);
        for (int i = 0; i < blocks.Count; i++)
        {
            HttpRequestItem? request = ParseBlock(blocks[i], names[i], collection.Warnings);
            if (request is not null) collection.Root.Requests.Add(request);
        }
        if (collection.Root.Requests.Count == 0) throw new ImportException("No request found in the .http file.");
        return collection;
    }

    /// <summary>Tách theo dòng <c>###</c>; biến file (ngoài phần thân request) gom vào <paramref name="variables"/>.</summary>
    private static List<List<string>> SplitBlocks(string[] lines, out List<string?> titles, Dictionary<string, string> variables)
    {
        List<List<string>> blocks = new();
        titles = new List<string?>();
        List<string> current = new();
        string? title = null;
        foreach (string line in lines)
        {
            if (line.TrimStart().StartsWith("###", StringComparison.Ordinal))
            {
                blocks.Add(current);
                titles.Add(title);
                current = new List<string>();
                string t = line.TrimStart()[3..].Trim();
                title = t.Length == 0 ? null : t;
                continue;
            }
            current.Add(line);
        }
        blocks.Add(current);
        titles.Add(title);

        // Biến file chỉ nằm trước dòng request của từng khối.
        foreach (List<string> block in blocks)
        {
            for (int i = 0; i < block.Count; i++)
            {
                string trimmed = block[i].Trim();
                if (RequestLineRegex().IsMatch(trimmed)) break;
                Match m = VariableRegex().Match(trimmed);
                if (!m.Success) continue;
                variables[m.Groups[1].Value] = m.Groups[2].Value.Trim();
                block[i] = string.Empty;
            }
        }
        return blocks;
    }

    private static HttpRequestItem? ParseBlock(List<string> lines, string? title, List<string> warnings)
    {
        int i = 0;
        string? name = title;
        string? requestLine = null;
        for (; i < lines.Count; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.Length == 0) continue;
            Match nameMatch = NameDirectiveRegex().Match(trimmed);
            if (nameMatch.Success)
            {
                name ??= nameMatch.Groups[2].Value.Trim();
                continue;
            }
            if (trimmed.StartsWith('#') || trimmed.StartsWith("//", StringComparison.Ordinal)) continue;
            requestLine = trimmed;
            i++;
            break;
        }
        if (requestLine is null) return null;

        string method = "GET";
        string url = requestLine;
        Match rl = RequestLineRegex().Match(requestLine);
        if (rl.Success)
        {
            method = rl.Groups[1].Value.ToUpperInvariant();
            url = rl.Groups[2].Value.Trim();
        }
        else if (requestLine.EndsWith(" HTTP/1.1", StringComparison.OrdinalIgnoreCase))
        {
            url = requestLine[..^9].Trim();
        }

        // Query viết nhiều dòng: dòng bắt đầu bằng ? hoặc &.
        while (i < lines.Count && lines[i].TrimStart() is { Length: > 0 } cont && (cont[0] == '?' || cont[0] == '&'))
        {
            url += cont.Trim();
            i++;
        }

        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
        for (; i < lines.Count; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.Length == 0) { i++; break; }
            if (trimmed.StartsWith('#') || trimmed.StartsWith("//", StringComparison.Ordinal)) continue;
            int colon = trimmed.IndexOf(':');
            if (colon > 0) headers[trimmed[..colon].Trim()] = trimmed[(colon + 1)..].Trim();
        }

        List<string> bodyLines = lines.Skip(i).ToList();
        // Bỏ dòng trống và chú thích ở cuối khối (thuộc phần ngăn cách trước ### kế tiếp).
        while (bodyLines.Count > 0 && IsSeparatorLine(bodyLines[^1].Trim())) bodyLines.RemoveAt(bodyLines.Count - 1);
        string body = string.Join("\n", bodyLines);

        HttpRequestItem item = new()
        {
            Name = name ?? CurlImporter.NameFromUrl(method, url),
            Method = method,
            Url = url,
            Auth = new AuthSettings { Type = AuthType.Inherit },
        };
        if (body.TrimStart().StartsWith("< ", StringComparison.Ordinal))
        {
            warnings.Add($"Body from file in '{item.Name}' is not supported; skipped.");
        }
        else if (body.Length > 0)
        {
            string? ct = BodyHelper.FindHeader(headers, "Content-Type");
            item.Body = BodyHelper.FromWire(ct, body);
            if (item.Body.Type == BodyType.FormUrlEncoded)
                item.Body.Content = BodyHelper.UrlEncodedToLines(body.Replace("\n", string.Empty));
        }
        item.Headers = new Dictionary<string, string>(headers);
        return item;
    }

    /// <summary>Dòng trống hoặc chú thích <c>#</c>/<c>//</c> ở cuối khối thuộc phần ngăn cách, không phải body.</summary>
    private static bool IsSeparatorLine(string trimmed)
        => trimmed.Length == 0 || trimmed.StartsWith('#') || trimmed.StartsWith("//", StringComparison.Ordinal);
}
