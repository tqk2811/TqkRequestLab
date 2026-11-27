using System.Text.Json.Nodes;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Curl;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Har;

/// <summary>Đọc HAR 1.2 (file lưu từ DevTools): mỗi entry thành một request, bỏ phần response.</summary>
public class HarImporter : ICollectionImporter
{
    public const string Id = "har";

    /// <summary>Header do trình duyệt/HTTP2 tự sinh, gửi lại không có ý nghĩa.</summary>
    private static readonly HashSet<string> _skippedHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "content-length", "host", "connection",
    };

    public string FormatId => Id;

    public bool CanRead(string content)
        => JsonHelper.TryParse(content) is JsonObject root && root.Obj("log") is { } log && log["entries"] is JsonArray;

    public ImportedCollection Read(string content, string? sourceName = null)
    {
        JsonNode root = JsonHelper.Parse(content);
        JsonObject log = root.Obj("log") ?? throw new ImportException("Not a HAR file (missing 'log').");
        ImportedCollection collection = ImportedCollection.Create(sourceName ?? log.Obj("creator").Str("name") ?? "HAR");

        foreach (JsonNode? entry in log.Arr("entries"))
        {
            JsonObject? request = entry.Obj("request");
            if (request is null) continue;
            string method = (request.Str("method") ?? "GET").ToUpperInvariant();
            string url = request.Str("url") ?? string.Empty;

            HttpRequestItem item = new()
            {
                Name = entry.Str("comment") is { Length: > 0 } comment ? comment : CurlImporter.NameFromUrl(method, url),
                Method = method,
                Url = url,
                Auth = new AuthSettings { Type = AuthType.Inherit },
            };
            foreach (JsonNode? h in request.Arr("headers"))
            {
                string? name = h.Str("name");
                if (string.IsNullOrEmpty(name) || name.StartsWith(':') || _skippedHeaders.Contains(name)) continue;
                item.Headers[name] = h.Str("value") ?? string.Empty;
            }

            JsonObject? postData = request.Obj("postData");
            if (postData is not null)
            {
                string? mime = postData.Str("mimeType");
                string? text = postData.Str("text");
                if (string.IsNullOrEmpty(text) && postData["params"] is JsonArray ps && ps.Count > 0)
                {
                    if (mime?.Contains("multipart", StringComparison.OrdinalIgnoreCase) == true)
                        collection.Warnings.Add($"Multipart body of '{item.Name}' is not supported yet; skipped.");
                    else
                        item.Body = new RequestBody
                        {
                            Type = BodyType.FormUrlEncoded,
                            Content = BodyHelper.LinesFromPairs(ps.Select(p => new KeyValuePair<string, string>(p.Str("name") ?? string.Empty, p.Str("value") ?? string.Empty))),
                        };
                }
                else if (mime?.Contains("multipart", StringComparison.OrdinalIgnoreCase) == true)
                {
                    collection.Warnings.Add($"Multipart body of '{item.Name}' is not supported yet; skipped.");
                }
                else
                {
                    item.Body = BodyHelper.FromWire(mime ?? BodyHelper.FindHeader(item.Headers, "Content-Type"), text);
                }
                // Body form do executor tự đặt Content-Type (như CurlImporter); giữ header gốc sẽ gửi trùng.
                if (item.Body.Type == BodyType.FormUrlEncoded)
                    foreach (string key in item.Headers.Keys.Where(k => k.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)).ToList())
                        item.Headers.Remove(key);
            }
            collection.Root.Requests.Add(item);
        }
        new SecretExtractor(collection).Apply();
        return collection;
    }
}
