using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Curl;

/// <summary>Đọc một hoặc nhiều lệnh cURL thành request HTTP.</summary>
public class CurlImporter : ICollectionImporter
{
    public const string Id = "curl";

    private static readonly HashSet<string> _flagsWithValue = new(StringComparer.Ordinal)
    {
        "-o", "--output", "-m", "--max-time", "--connect-timeout", "-x", "--proxy", "-U", "--proxy-user",
        "--cacert", "--cert", "-E", "--key", "-c", "--cookie-jar", "-w", "--write-out", "--resolve",
        "--retry", "-r", "--range", "-T", "--upload-file", "--limit-rate", "-K", "--config", "--interface",
    };

    public string FormatId => Id;

    public bool CanRead(string content) => content.TrimStart().StartsWith("curl", StringComparison.OrdinalIgnoreCase);

    public ImportedCollection Read(string content, string? sourceName = null)
    {
        ImportedCollection collection = ImportedCollection.Create(sourceName ?? "cURL");
        foreach (List<string> command in SplitCommands(new CurlTokenizer(content).Tokenize()))
            collection.Root.Requests.Add(Parse(command, collection.Warnings));
        if (collection.Root.Requests.Count == 0) throw new ImportException("No curl command found.");
        new SecretExtractor(collection).Apply();
        return collection;
    }

    /// <summary>Đọc đúng một lệnh (lệnh đầu tiên nếu dán nhiều).</summary>
    public HttpRequestItem ParseSingle(string command)
    {
        List<string>? first = SplitCommands(new CurlTokenizer(command).Tokenize()).FirstOrDefault();
        return first is null ? throw new ImportException("No curl command found.") : Parse(first, []);
    }

    private static IEnumerable<List<string>> SplitCommands(List<string?> tokens)
    {
        List<string>? current = null;
        foreach (string? token in tokens)
        {
            if (token is null)
            {
                if (current is { Count: > 0 }) yield return current;
                current = null;
                continue;
            }
            if (current is null)
            {
                if (!string.Equals(token, "curl", StringComparison.OrdinalIgnoreCase)
                    && !token.EndsWith("curl.exe", StringComparison.OrdinalIgnoreCase)) continue;
                current = new List<string>();
                continue;
            }
            current.Add(token);
        }
        if (current is { Count: > 0 }) yield return current;
    }

    private static HttpRequestItem Parse(List<string> args, List<string> warnings)
    {
        string? method = null;
        string? url = null;
        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
        List<string> data = new();
        List<string> queryData = new();
        bool getMode = false;
        bool head = false;
        AuthSettings auth = new() { Type = AuthType.Inherit };

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            string? inline = null;
            if (arg.StartsWith("--", StringComparison.Ordinal) && arg.Contains('='))
            {
                int eq = arg.IndexOf('=');
                inline = arg[(eq + 1)..];
                arg = arg[..eq];
            }
            string Next() => inline ?? (i + 1 < args.Count ? args[++i] : string.Empty);

            // Cờ ngắn dính giá trị: -XPOST, -H'k: v'.
            if (arg.Length > 2 && arg[0] == '-' && arg[1] != '-' && "XHdubAeF".Contains(arg[1]))
            {
                inline = arg[2..];
                arg = arg[..2];
            }

            switch (arg)
            {
                case "-X" or "--request": method = Next(); break;
                case "-H" or "--header":
                    string h = Next();
                    int colon = h.IndexOf(':');
                    if (colon > 0) headers[h[..colon].Trim()] = h[(colon + 1)..].Trim();
                    break;
                case "-d" or "--data" or "--data-raw" or "--data-binary" or "--data-ascii":
                    string d = Next();
                    if (d.StartsWith('@') && arg != "--data-raw") warnings.Add($"Data from file '{d[1..]}' is not supported.");
                    else data.Add(d);
                    break;
                case "--data-urlencode":
                    data.Add(EncodeDataUrlEncode(Next()));
                    break;
                case "--json":
                    data.Add(Next());
                    headers.TryAdd("Content-Type", "application/json");
                    headers.TryAdd("Accept", "application/json");
                    break;
                case "-u" or "--user":
                    string user = Next();
                    int sep = user.IndexOf(':');
                    auth = new AuthSettings
                    {
                        Type = AuthType.Basic,
                        Username = sep < 0 ? user : user[..sep],
                        Password = sep < 0 ? string.Empty : user[(sep + 1)..],
                    };
                    break;
                case "-A" or "--user-agent": headers["User-Agent"] = Next(); break;
                case "-e" or "--referer": headers["Referer"] = Next(); break;
                case "-b" or "--cookie":
                    string cookie = Next();
                    if (cookie.Contains('=')) headers["Cookie"] = cookie;
                    else warnings.Add($"Cookie file '{cookie}' is not supported.");
                    break;
                case "-F" or "--form" or "--form-string":
                    warnings.Add("Multipart form data (-F) is not supported yet; field '" + Next() + "' skipped.");
                    break;
                case "-G" or "--get": getMode = true; break;
                case "-I" or "--head": head = true; break;
                case "--url": url = Next(); break;
                case "--compressed":
                    headers.TryAdd("Accept-Encoding", "gzip, deflate, br");
                    break;
                default:
                    if (_flagsWithValue.Contains(arg)) { Next(); break; }
                    if (arg.StartsWith('-')) break;
                    url ??= arg;
                    break;
            }
        }

        if (url is null) throw new ImportException("curl command has no URL.");

        if (getMode && data.Count > 0)
        {
            queryData.AddRange(data);
            data.Clear();
        }
        if (queryData.Count > 0) url += (url.Contains('?') ? "&" : "?") + string.Join("&", queryData);

        string text = string.Join("&", data);
        RequestBody body = new();
        if (data.Count > 0)
        {
            string? contentType = BodyHelper.FindHeader(headers, "Content-Type");
            // curl -d không kèm Content-Type sẽ gửi application/x-www-form-urlencoded, nhưng JSON dán vào thường thiếu header.
            if (contentType is null && BodyHelper.GuessType(null, text) == BodyType.Text && text.Contains('='))
                contentType = "application/x-www-form-urlencoded";
            body = BodyHelper.FromWire(contentType, text);
            if (body.Type == BodyType.FormUrlEncoded) RemoveHeader(headers, "Content-Type");
        }

        method ??= head ? "HEAD" : data.Count > 0 ? "POST" : "GET";
        method = method.ToUpperInvariant();

        if (auth.Type == AuthType.Inherit && TryReadAuthorization(headers, out AuthSettings? fromHeader))
            auth = fromHeader!;

        return new HttpRequestItem
        {
            Name = NameFromUrl(method, url),
            Method = method,
            Url = url,
            Headers = new Dictionary<string, string>(headers),
            Body = body,
            Auth = auth,
        };
    }

    private static void RemoveHeader(Dictionary<string, string> headers, string name)
    {
        string? key = headers.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
        if (key is not null) headers.Remove(key);
    }

    /// <summary>Header <c>Authorization: Bearer x</c> chuyển sang auth Bearer cho gọn.</summary>
    private static bool TryReadAuthorization(Dictionary<string, string> headers, out AuthSettings? auth)
    {
        auth = null;
        if (!headers.TryGetValue("Authorization", out string? value)) return false;
        if (!value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
        auth = new AuthSettings { Type = AuthType.Bearer, Token = value[7..].Trim() };
        headers.Remove("Authorization");
        return true;
    }

    private static string EncodeDataUrlEncode(string value)
    {
        int eq = value.IndexOf('=');
        if (eq < 0) return Uri.EscapeDataString(value);
        return value[..eq] + "=" + Uri.EscapeDataString(value[(eq + 1)..]);
    }

    /// <summary>Tên request: <c>METHOD /path</c>.</summary>
    internal static string NameFromUrl(string method, string url)
    {
        string path = url;
        int scheme = path.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0)
        {
            int slash = path.IndexOf('/', scheme + 3);
            path = slash < 0 ? "/" : path[slash..];
        }
        int q = path.IndexOfAny(['?', '#']);
        if (q >= 0) path = path[..q];
        return $"{method} {(path.Length == 0 ? "/" : path)}";
    }
}
