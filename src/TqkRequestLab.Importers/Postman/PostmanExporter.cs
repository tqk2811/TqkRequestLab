using System.Text.Json.Nodes;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Postman;

/// <summary>
/// Ghi Postman Collection v2.1. Collection của Postman không chứa environment nên environment không được xuất;
/// biến của folder gốc thành biến collection. Header của folder (Postman không có) được gộp vào từng request.
/// </summary>
public class PostmanExporter : ICollectionExporter
{
    public const string SchemaUrl = "https://schema.getpostman.com/json/collection/v2.1.0/collection.json";

    public string FormatId => PostmanImporter.Id;

    public string FileExtension => ".json";

    public string Write(ImportedCollection collection)
    {
        JsonObject root = new()
        {
            ["info"] = new JsonObject
            {
                ["_postman_id"] = Guid.NewGuid().ToString(),
                ["name"] = collection.Name,
                ["schema"] = SchemaUrl,
            },
            ["item"] = WriteItems(collection.Root, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)),
        };
        if (WriteAuth(collection.Root.Settings.Auth) is { } auth) root["auth"] = auth;
        if (collection.Root.Settings.Variables.Count > 0)
            root["variable"] = new JsonArray(collection.Root.Settings.Variables
                .Select(v => (JsonNode)new JsonObject { ["key"] = v.Key, ["value"] = v.Value }).ToArray());
        return JsonHelper.Write(root);
    }

    private static JsonArray WriteItems(ImportedFolder folder, Dictionary<string, string> inheritedHeaders)
    {
        Dictionary<string, string> headers = new(inheritedHeaders, StringComparer.OrdinalIgnoreCase);
        foreach ((string k, string v) in folder.Settings.Headers) headers[k] = v;

        JsonArray items = new();
        foreach (ImportedFolder sub in folder.Folders)
        {
            JsonObject node = new() { ["name"] = sub.Name, ["item"] = WriteItems(sub, headers) };
            if (WriteAuth(sub.Settings.Auth) is { } auth) node["auth"] = auth;
            if (sub.Settings.Variables.Count > 0)
                node["variable"] = new JsonArray(sub.Settings.Variables
                    .Select(v => (JsonNode)new JsonObject { ["key"] = v.Key, ["value"] = v.Value }).ToArray());
            items.Add(node);
        }
        foreach (HttpRequestItem request in folder.Requests)
            items.Add(new JsonObject { ["name"] = request.Name, ["request"] = WriteRequest(request, headers) });
        return items;
    }

    private static JsonObject WriteRequest(HttpRequestItem request, Dictionary<string, string> inheritedHeaders)
    {
        Dictionary<string, string> headers = new(inheritedHeaders, StringComparer.OrdinalIgnoreCase);
        foreach ((string k, string v) in request.Headers) headers[k] = v;

        JsonObject node = new()
        {
            ["method"] = request.Method.ToUpperInvariant(),
            ["header"] = new JsonArray(headers.Select(h => (JsonNode)new JsonObject { ["key"] = h.Key, ["value"] = h.Value }).ToArray()),
        };
        if (WriteBody(request.Body) is { } body) node["body"] = body;
        node["url"] = WriteUrl(request.Url);
        if (WriteAuth(request.Auth) is { } auth) node["auth"] = auth;
        return node;
    }

    private static JsonObject WriteUrl(string url)
    {
        JsonObject node = new() { ["raw"] = url };
        string rest = url;
        int scheme = rest.IndexOf("://", StringComparison.Ordinal);
        if (scheme > 0)
        {
            node["protocol"] = rest[..scheme];
            rest = rest[(scheme + 3)..];
        }
        int q = rest.IndexOf('?');
        string query = q >= 0 ? rest[(q + 1)..] : string.Empty;
        if (q >= 0) rest = rest[..q];
        int slash = rest.IndexOf('/');
        string host = slash >= 0 ? rest[..slash] : rest;
        string path = slash >= 0 ? rest[(slash + 1)..] : string.Empty;
        node["host"] = new JsonArray(host.Split('.').Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
        if (path.Length > 0)
            node["path"] = new JsonArray(path.Split('/').Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
        if (query.Length > 0)
            node["query"] = new JsonArray(query.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p =>
            {
                int eq = p.IndexOf('=');
                return (JsonNode)new JsonObject { ["key"] = eq < 0 ? p : p[..eq], ["value"] = eq < 0 ? null : p[(eq + 1)..] };
            }).ToArray());
        return node;
    }

    private static JsonObject? WriteBody(RequestBody body)
    {
        switch (body.Type)
        {
            case BodyType.None:
                return null;
            case BodyType.FormUrlEncoded:
                return new JsonObject
                {
                    ["mode"] = "urlencoded",
                    ["urlencoded"] = new JsonArray(BodyHelper.ParseLines(body.Content)
                        .Select(p => (JsonNode)new JsonObject { ["key"] = p.Key, ["value"] = p.Value, ["type"] = "text" }).ToArray()),
                };
            default:
                string language = body.Type switch { BodyType.Json => "json", BodyType.Xml => "xml", _ => "text" };
                return new JsonObject
                {
                    ["mode"] = "raw",
                    ["raw"] = body.Content ?? string.Empty,
                    ["options"] = new JsonObject { ["raw"] = new JsonObject { ["language"] = language } },
                };
        }
    }

    /// <summary>null với <see cref="AuthType.Inherit"/> (Postman hiểu thiếu khoá là kế thừa).</summary>
    private static JsonObject? WriteAuth(AuthSettings auth)
    {
        static JsonArray Params(params (string Key, string? Value)[] values)
            => new(values.Select(v => (JsonNode)new JsonObject { ["key"] = v.Key, ["value"] = v.Value ?? string.Empty, ["type"] = "string" }).ToArray());

        return auth.Type switch
        {
            AuthType.None => new JsonObject { ["type"] = "noauth" },
            AuthType.Basic => new JsonObject { ["type"] = "basic", ["basic"] = Params(("username", auth.Username), ("password", auth.Password)) },
            AuthType.Bearer => new JsonObject { ["type"] = "bearer", ["bearer"] = Params(("token", auth.Token)) },
            AuthType.ApiKey => new JsonObject
            {
                ["type"] = "apikey",
                ["apikey"] = Params(("key", auth.Key), ("value", auth.Value), ("in", auth.In == ApiKeyLocation.Query ? "query" : "header")),
            },
            _ => null,
        };
    }
}
