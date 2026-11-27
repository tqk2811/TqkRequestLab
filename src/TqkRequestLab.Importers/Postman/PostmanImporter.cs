using System.Text.Json.Nodes;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Postman;

/// <summary>
/// Đọc Postman Collection v2.0/v2.1 (và file environment của Postman).
/// Cú pháp biến <c>{{name}}</c> của Postman trùng với app nên giữ nguyên chuỗi.
/// </summary>
public class PostmanImporter : ICollectionImporter
{
    public const string Id = "postman";

    public string FormatId => Id;

    public bool CanRead(string content)
    {
        JsonNode? root = JsonHelper.TryParse(content);
        if (root is not JsonObject) return false;
        string? schema = root.Obj("info").Str("schema");
        if (schema is not null && schema.Contains("getpostman.com", StringComparison.OrdinalIgnoreCase)) return true;
        return IsEnvironment(root);
    }

    private static bool IsEnvironment(JsonNode root)
        => root.Str("_postman_variable_scope") is "environment" or "globals"
            || (root["values"] is JsonArray && root.Str("name") is not null && root["item"] is null && root["info"] is null);

    public ImportedCollection Read(string content, string? sourceName = null)
    {
        JsonNode root = JsonHelper.Parse(content);
        if (IsEnvironment(root))
        {
            string envName = root.Str("name") ?? sourceName ?? "Postman";
            ImportedCollection envOnly = ImportedCollection.Create(envName);
            // Biến "type": "secret" vào .secrets.local.yaml, không ghi vào file environment được git theo dõi.
            Dictionary<string, string> secrets = ReadVariables(root.Arr("values"), secretsOnly: true);
            envOnly.Environments.Add(new EnvironmentSettings
            {
                Name = envName,
                Variables = ReadVariables(root.Arr("values"), secretsOnly: false),
            });
            if (secrets.Count > 0) envOnly.EnvironmentSecrets[envName] = secrets;
            return envOnly;
        }

        JsonObject info = root.Obj("info") ?? throw new ImportException("Not a Postman collection (missing 'info').");
        ImportedCollection collection = ImportedCollection.Create(info.Str("name") ?? sourceName ?? "Postman");
        collection.Root.Settings.Auth = ReadAuth(root.Obj("auth"), collection.Warnings);
        // Biến collection "type": "secret" vào .secrets.local.yaml (giữ tên để {{tên}} trong request vẫn đúng).
        collection.Root.Settings.Variables = ReadVariables(root.Arr("variable"), secretsOnly: false);
        foreach ((string key, string value) in ReadVariables(root.Arr("variable"), secretsOnly: true))
            collection.Secrets[key] = value;
        if (root.Arr("event").Count > 0) collection.Warnings.Add("Collection scripts are not imported.");
        ReadItems(root.Arr("item"), collection.Root, collection.Warnings);
        new SecretExtractor(collection).Apply();
        return collection;
    }

    private static void ReadItems(JsonArray items, ImportedFolder folder, List<string> warnings)
    {
        foreach (JsonNode? item in items)
        {
            if (item is not JsonObject obj) continue;
            string name = obj.Str("name") ?? "Untitled";
            if (obj["item"] is JsonArray children)
            {
                ImportedFolder sub = new() { Name = name };
                sub.Settings.Auth = ReadAuth(obj.Obj("auth"), warnings);
                sub.Settings.Variables = ReadVariables(obj.Arr("variable"));
                if (obj.Arr("event").Count > 0) warnings.Add($"Scripts of folder '{name}' are not imported.");
                ReadItems(children, sub, warnings);
                folder.Folders.Add(sub);
            }
            else if (obj["request"] is { } request)
            {
                if (obj.Arr("event").Count > 0) warnings.Add($"Scripts of request '{name}' are not imported.");
                folder.Requests.Add(ReadRequest(name, request, warnings));
            }
        }
    }

    private static HttpRequestItem ReadRequest(string name, JsonNode request, List<string> warnings)
    {
        if (request is JsonValue)
            return new HttpRequestItem { Name = name, Url = JsonHelper.AsString(request) ?? string.Empty };

        HttpRequestItem item = new()
        {
            Name = name,
            Method = (request.Str("method") ?? "GET").ToUpperInvariant(),
            Url = ReadUrl(request["url"]),
            Auth = request["auth"] is JsonObject ? ReadAuth(request.Obj("auth"), warnings) : new AuthSettings(),
        };
        foreach (JsonNode? h in request.Arr("header"))
        {
            if (h is null || h.Bool("disabled")) continue;
            string? key = h.Str("key");
            if (!string.IsNullOrEmpty(key)) item.Headers[key] = h.Str("value") ?? string.Empty;
        }
        item.Body = ReadBody(request.Obj("body"), item, warnings);
        return item;
    }

    private static string ReadUrl(JsonNode? url)
    {
        if (url is null) return string.Empty;
        if (url is JsonValue) return JsonHelper.AsString(url) ?? string.Empty;
        string? raw = url.Str("raw");
        if (!string.IsNullOrEmpty(raw)) return raw;

        // Không có raw: ghép lại từ các phần.
        string protocol = url.Str("protocol") is { } p ? p + "://" : string.Empty;
        string host = url["host"] is JsonArray ha ? string.Join(".", ha.Select(JsonHelper.AsString)) : url.Str("host") ?? string.Empty;
        string port = url.Str("port") is { } pt ? ":" + pt : string.Empty;
        string path = url["path"] is JsonArray pa ? "/" + string.Join("/", pa.Select(x => x is JsonObject o ? o.Str("value") : JsonHelper.AsString(x))) : url.Str("path") ?? string.Empty;
        List<string> query = url.Arr("query").Where(q => q is not null && !q.Bool("disabled"))
            .Select(q => q!.Str("key") + (q.Str("value") is { } v ? "=" + v : string.Empty)).ToList();
        return protocol + host + port + path + (query.Count > 0 ? "?" + string.Join("&", query) : string.Empty);
    }

    private static RequestBody ReadBody(JsonObject? body, HttpRequestItem item, List<string> warnings)
    {
        if (body is null || body.Bool("disabled")) return new RequestBody();
        switch (body.Str("mode"))
        {
            case "raw":
                string raw = body.Str("raw") ?? string.Empty;
                string? language = body.Obj("options").Obj("raw").Str("language");
                BodyType type = language switch
                {
                    "json" => BodyType.Json,
                    "xml" or "html" => BodyType.Xml,
                    "text" or "javascript" => BodyType.Text,
                    _ => BodyHelper.GuessType(BodyHelper.FindHeader(item.Headers, "Content-Type"), raw),
                };
                return new RequestBody { Type = type, Content = raw };
            case "urlencoded":
                return new RequestBody
                {
                    Type = BodyType.FormUrlEncoded,
                    Content = BodyHelper.LinesFromPairs(body.Arr("urlencoded")
                        .Where(p => p is not null && !p.Bool("disabled"))
                        .Select(p => new KeyValuePair<string, string>(p!.Str("key") ?? string.Empty, p.Str("value") ?? string.Empty))),
                };
            case "graphql":
                JsonObject? gql = body.Obj("graphql");
                JsonObject payload = new() { ["query"] = gql.Str("query") ?? string.Empty };
                string? variables = gql.Str("variables");
                if (!string.IsNullOrWhiteSpace(variables) && JsonHelper.TryParse(variables) is { } vars) payload["variables"] = vars;
                return new RequestBody { Type = BodyType.Json, Content = JsonHelper.Write(payload) };
            case "formdata":
                warnings.Add($"Multipart form body of '{item.Name}' is not supported yet; skipped.");
                return new RequestBody();
            case "file":
                warnings.Add($"File body of '{item.Name}' is not supported; skipped.");
                return new RequestBody();
            default:
                return new RequestBody();
        }
    }

    /// <summary>Thiếu khoá <c>auth</c> là kế thừa; <c>noauth</c> là tắt.</summary>
    private static AuthSettings ReadAuth(JsonObject? auth, List<string> warnings)
    {
        if (auth is null) return new AuthSettings { Type = AuthType.Inherit };
        string type = auth.Str("type") ?? "noauth";
        string? Param(string key)
        {
            JsonNode? section = auth[type];
            // v2.1: mảng {key, value}; v2.0: object key → value.
            if (section is JsonArray arr)
                return arr.FirstOrDefault(x => x?.Str("key") == key)?.Str("value");
            return section.Str(key);
        }

        switch (type)
        {
            case "noauth": return new AuthSettings { Type = AuthType.None };
            case "inherit": return new AuthSettings { Type = AuthType.Inherit };
            case "basic": return new AuthSettings { Type = AuthType.Basic, Username = Param("username"), Password = Param("password") };
            case "bearer": return new AuthSettings { Type = AuthType.Bearer, Token = Param("token") };
            case "apikey":
                return new AuthSettings
                {
                    Type = AuthType.ApiKey,
                    Key = Param("key"),
                    Value = Param("value"),
                    In = Param("in") == "query" ? ApiKeyLocation.Query : ApiKeyLocation.Header,
                };
            default:
                warnings.Add($"Auth type '{type}' is not supported yet; set to inherit.");
                return new AuthSettings { Type = AuthType.Inherit };
        }
    }

    /// <param name="secretsOnly">null: mọi biến; true: chỉ biến <c>type: secret</c>; false: trừ biến secret.</param>
    private static Dictionary<string, string> ReadVariables(JsonArray values, bool? secretsOnly = null)
    {
        Dictionary<string, string> result = new();
        foreach (JsonNode? v in values)
        {
            if (v is null || v.Bool("disabled") || (v["enabled"] is JsonValue && !v.Bool("enabled"))) continue;
            if (secretsOnly is not null && (v.Str("type") == "secret") != secretsOnly) continue;
            string? key = v.Str("key");
            if (!string.IsNullOrEmpty(key)) result[key] = v.Str("value") ?? string.Empty;
        }
        return result;
    }
}
