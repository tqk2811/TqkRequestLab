using System.Text.Json.Nodes;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Har;

/// <summary>
/// Ghi HAR 1.2 chỉ gồm phần request (response để trống). HAR không có folder/auth/biến:
/// header và auth kế thừa được gộp vào từng request, biến <c>{{name}}</c> giữ nguyên văn bản.
/// </summary>
public class HarExporter : ICollectionExporter
{
    public string FormatId => HarImporter.Id;

    public string FileExtension => ".har";

    public string Write(ImportedCollection collection)
    {
        string now = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        JsonArray entries = new();
        foreach ((_, HttpRequestItem flat) in RequestFlattener.Flatten(collection.Root))
        {
            HttpRequestItem request = RequestFlattener.ApplyAuth(flat);
            string? wire = BodyHelper.ToWireText(request.Body);
            JsonObject req = new()
            {
                ["method"] = request.Method.ToUpperInvariant(),
                ["url"] = request.Url,
                ["httpVersion"] = "HTTP/1.1",
                ["cookies"] = new JsonArray(),
                ["headers"] = new JsonArray(request.Headers.Select(h => (JsonNode)new JsonObject { ["name"] = h.Key, ["value"] = h.Value }).ToArray()),
                ["queryString"] = QueryString(request.Url),
                ["headersSize"] = -1,
                ["bodySize"] = wire is null ? 0 : System.Text.Encoding.UTF8.GetByteCount(wire),
            };
            if (wire is not null)
                req["postData"] = new JsonObject
                {
                    ["mimeType"] = BodyHelper.FindHeader(request.Headers, "Content-Type") ?? BodyHelper.DefaultContentType(request.Body.Type) ?? "text/plain",
                    ["text"] = wire,
                };

            entries.Add(new JsonObject
            {
                ["startedDateTime"] = now,
                ["time"] = 0,
                ["comment"] = request.Name,
                ["request"] = req,
                ["response"] = new JsonObject
                {
                    ["status"] = 0,
                    ["statusText"] = "",
                    ["httpVersion"] = "HTTP/1.1",
                    ["cookies"] = new JsonArray(),
                    ["headers"] = new JsonArray(),
                    ["content"] = new JsonObject { ["size"] = 0, ["mimeType"] = "" },
                    ["redirectURL"] = "",
                    ["headersSize"] = -1,
                    ["bodySize"] = -1,
                },
                ["cache"] = new JsonObject(),
                ["timings"] = new JsonObject { ["send"] = 0, ["wait"] = 0, ["receive"] = 0 },
            });
        }

        JsonObject root = new()
        {
            ["log"] = new JsonObject
            {
                ["version"] = "1.2",
                ["creator"] = new JsonObject { ["name"] = "TqkRequestLab", ["version"] = "1.0" },
                ["comment"] = collection.Name,
                ["entries"] = entries,
            },
        };
        return JsonHelper.Write(root);
    }

    private static JsonArray QueryString(string url)
    {
        int q = url.IndexOf('?');
        if (q < 0) return new JsonArray();
        string query = url[(q + 1)..];
        int hash = query.IndexOf('#');
        if (hash >= 0) query = query[..hash];
        return new JsonArray(query.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p =>
        {
            int eq = p.IndexOf('=');
            return (JsonNode)new JsonObject { ["name"] = eq < 0 ? p : p[..eq], ["value"] = eq < 0 ? "" : p[(eq + 1)..] };
        }).ToArray());
    }
}
