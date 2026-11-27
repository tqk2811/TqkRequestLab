using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;

namespace TqkRequestLab.Importers.Insomnia;

/// <summary>
/// Phần chung của Insomnia v4 (JSON) và v5 (YAML): request, auth, header, body có cùng tên trường ở cả hai bản.
/// Đổi cú pháp biến <c>{{ _.name }}</c> của Insomnia sang <c>{{name}}</c> và ngược lại.
/// </summary>
public partial class InsomniaMapper
{
    private readonly List<string> _warnings;

    public InsomniaMapper(List<string> warnings)
    {
        _warnings = warnings;
    }

    [GeneratedRegex(@"\{\{\s*(?:_\.)?([\w.\-\[\]'""]+?)\s*\}\}")]
    private static partial Regex InsomniaVariableRegex();

    [GeneratedRegex(@"\{\{([\w.\-]+)\}\}")]
    private static partial Regex AppVariableRegex();

    /// <summary><c>{{ _.baseUrl }}</c> / <c>{{baseUrl}}</c> thành <c>{{baseUrl}}</c>. Template tag <c>{% %}</c> giữ nguyên và báo lưu ý.</summary>
    public string? FromInsomnia(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (text.Contains("{%", StringComparison.Ordinal))
            _warnings.Add("Insomnia template tags ({% ... %}) are kept as text: " + Shorten(text));
        return InsomniaVariableRegex().Replace(text, m => "{{" + m.Groups[1].Value + "}}");
    }

    public static string? ToInsomnia(string? text)
        => string.IsNullOrEmpty(text) ? text : AppVariableRegex().Replace(text, m => "{{ _." + m.Groups[1].Value + " }}");

    private static string Shorten(string text) => text.Length <= 60 ? text : text[..60] + "...";

    public HttpRequestItem ReadRequest(JsonNode node)
    {
        string name = node.Str("name") ?? "Untitled";
        string url = FromInsomnia(node.Str("url")) ?? string.Empty;
        List<string> query = node.Arr("parameters").Where(p => p is not null && !p.Bool("disabled") && !string.IsNullOrEmpty(p.Str("name")))
            .Select(p => FromInsomnia(p!.Str("name")) + "=" + FromInsomnia(p.Str("value"))).ToList();
        if (query.Count > 0) url += (url.Contains('?') ? "&" : "?") + string.Join("&", query);

        HttpRequestItem item = new()
        {
            Name = name,
            Method = (node.Str("method") ?? "GET").ToUpperInvariant(),
            Url = url,
            Headers = ReadHeaders(node.Arr("headers")),
            Auth = ReadAuth(node.Obj("authentication")),
        };
        item.Body = ReadBody(node.Obj("body"), item);
        return item;
    }

    public Dictionary<string, string> ReadHeaders(JsonArray headers)
    {
        Dictionary<string, string> result = new();
        foreach (JsonNode? h in headers)
        {
            if (h is null || h.Bool("disabled")) continue;
            string? key = FromInsomnia(h.Str("name"));
            if (!string.IsNullOrEmpty(key)) result[key] = FromInsomnia(h.Str("value")) ?? string.Empty;
        }
        return result;
    }

    private RequestBody ReadBody(JsonObject? body, HttpRequestItem item)
    {
        if (body is null) return new RequestBody();
        string? mime = body.Str("mimeType");
        if (mime is not null && mime.Contains("multipart", StringComparison.OrdinalIgnoreCase))
        {
            _warnings.Add($"Multipart body of '{item.Name}' is not supported yet; skipped.");
            return new RequestBody();
        }
        if (mime is not null && mime.Contains("x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
        {
            return new RequestBody
            {
                Type = BodyType.FormUrlEncoded,
                Content = BodyHelper.LinesFromPairs(body.Arr("params").Where(p => p is not null && !p.Bool("disabled"))
                    .Select(p => new KeyValuePair<string, string>(FromInsomnia(p!.Str("name")) ?? string.Empty, FromInsomnia(p.Str("value")) ?? string.Empty))),
            };
        }
        if (mime == "application/octet-stream" || body["fileName"] is not null)
        {
            _warnings.Add($"File body of '{item.Name}' is not supported; skipped.");
            return new RequestBody();
        }
        string? text = FromInsomnia(body.Str("text"));
        if (string.IsNullOrEmpty(text)) return new RequestBody();
        if (mime == "application/graphql") return new RequestBody { Type = BodyType.Json, Content = text };
        return new RequestBody { Type = BodyHelper.GuessType(mime ?? BodyHelper.FindHeader(item.Headers, "Content-Type"), text), Content = text };
    }

    /// <summary>Thiếu hoặc <c>{}</c> là kế thừa folder cha; <c>none</c> là tắt.</summary>
    public AuthSettings ReadAuth(JsonObject? auth)
    {
        if (auth is null || auth.Bool("disabled")) return new AuthSettings { Type = AuthType.Inherit };
        string? type = auth.Str("type");
        switch (type)
        {
            case null or "" or "inherit": return new AuthSettings { Type = AuthType.Inherit };
            case "none": return new AuthSettings { Type = AuthType.None };
            case "basic":
                return new AuthSettings { Type = AuthType.Basic, Username = FromInsomnia(auth.Str("username")), Password = FromInsomnia(auth.Str("password")) };
            case "bearer":
                string? prefix = auth.Str("prefix");
                if (!string.IsNullOrEmpty(prefix) && !prefix.Equals("Bearer", StringComparison.OrdinalIgnoreCase))
                    _warnings.Add($"Bearer prefix '{prefix}' is not supported; 'Bearer' is used.");
                return new AuthSettings { Type = AuthType.Bearer, Token = FromInsomnia(auth.Str("token")) };
            case "apikey":
                return new AuthSettings
                {
                    Type = AuthType.ApiKey,
                    Key = FromInsomnia(auth.Str("key")),
                    Value = FromInsomnia(auth.Str("value")),
                    In = auth.Str("addTo") == "queryParams" ? ApiKeyLocation.Query : ApiKeyLocation.Header,
                };
            default:
                _warnings.Add($"Auth type '{type}' is not supported yet; set to inherit.");
                return new AuthSettings { Type = AuthType.Inherit };
        }
    }

    public Dictionary<string, string> ReadData(JsonObject? data)
    {
        Dictionary<string, string> result = new();
        if (data is null) return result;
        foreach ((string key, JsonNode? value) in data)
        {
            if (value is JsonObject or JsonArray)
            {
                _warnings.Add($"Nested environment value '{key}' is stored as JSON text.");
                result[key] = value.ToJsonString();
                continue;
            }
            result[key] = FromInsomnia(JsonHelper.AsString(value)) ?? string.Empty;
        }
        return result;
    }

    // ---- Ghi ----

    public static JsonObject WriteRequestFields(HttpRequestItem request, JsonObject node)
    {
        node["name"] = request.Name;
        node["method"] = request.Method.ToUpperInvariant();
        node["url"] = ToInsomnia(request.Url);
        node["body"] = WriteBody(request.Body);
        node["parameters"] = new JsonArray();
        node["headers"] = WriteHeaders(request.Headers);
        node["authentication"] = WriteAuth(request.Auth);
        return node;
    }

    public static JsonArray WriteHeaders(Dictionary<string, string> headers)
        => new(headers.Select(h => (JsonNode)new JsonObject { ["name"] = ToInsomnia(h.Key), ["value"] = ToInsomnia(h.Value) }).ToArray());

    private static JsonObject WriteBody(RequestBody body)
    {
        switch (body.Type)
        {
            case BodyType.None:
                return new JsonObject();
            case BodyType.FormUrlEncoded:
                return new JsonObject
                {
                    ["mimeType"] = "application/x-www-form-urlencoded",
                    ["params"] = new JsonArray(BodyHelper.ParseLines(body.Content)
                        .Select(p => (JsonNode)new JsonObject { ["name"] = ToInsomnia(p.Key), ["value"] = ToInsomnia(p.Value) }).ToArray()),
                };
            default:
                return new JsonObject { ["mimeType"] = BodyHelper.DefaultContentType(body.Type), ["text"] = ToInsomnia(body.Content ?? string.Empty) };
        }
    }

    public static JsonObject WriteAuth(AuthSettings auth) => auth.Type switch
    {
        AuthType.None => new JsonObject { ["type"] = "none" },
        AuthType.Basic => new JsonObject { ["type"] = "basic", ["username"] = ToInsomnia(auth.Username), ["password"] = ToInsomnia(auth.Password) },
        AuthType.Bearer => new JsonObject { ["type"] = "bearer", ["token"] = ToInsomnia(auth.Token) },
        AuthType.ApiKey => new JsonObject
        {
            ["type"] = "apikey",
            ["key"] = ToInsomnia(auth.Key),
            ["value"] = ToInsomnia(auth.Value),
            ["addTo"] = auth.In == ApiKeyLocation.Query ? "queryParams" : "header",
        },
        _ => new JsonObject(),
    };

    public static JsonObject WriteData(Dictionary<string, string> variables)
    {
        JsonObject data = new();
        foreach ((string k, string v) in variables) data[k] = ToInsomnia(v);
        return data;
    }
}
