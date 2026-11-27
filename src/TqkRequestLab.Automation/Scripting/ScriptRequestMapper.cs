using System.Text.Json.Nodes;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Automation.Scripting;

/// <summary>
/// Chuyển request sang đối tượng JS <c>trl.request</c> (qua JSON) và chép thay đổi của script ngược lại.
/// Chỉ đưa ra các trường hay sửa: method, url, headers, body (tuỳ kind). Chuỗi còn nguyên <c>{{biến}}</c>.
/// </summary>
internal static class ScriptRequestMapper
{
    public static JsonObject ToJson(RequestItem request)
    {
        JsonObject o = new() { ["kind"] = request.Kind, ["name"] = request.Name };
        switch (request)
        {
            case HttpRequestItem h:
                o["method"] = h.Method; o["url"] = h.Url; o["headers"] = Headers(h.Headers); o["body"] = h.Body.Content;
                break;
            case SseRequestItem s:
                o["method"] = s.Method; o["url"] = s.Url; o["headers"] = Headers(s.Headers); o["body"] = s.Body.Content;
                break;
            case GraphQlRequestItem g:
                o["url"] = g.Url; o["headers"] = Headers(g.Headers); o["query"] = g.Query; o["variables"] = g.VariablesJson;
                break;
            case WebSocketRequestItem w:
                o["url"] = w.Url; o["headers"] = Headers(w.Headers); o["body"] = w.Message;
                break;
            case GrpcRequestItem r:
                o["url"] = r.Url; o["headers"] = Headers(r.Metadata); o["body"] = r.Body;
                break;
            case McpRequestItem m:
                o["url"] = m.Url; o["headers"] = Headers(m.Headers); o["body"] = m.ArgumentsJson;
                break;
        }
        return o;
    }

    public static void Apply(RequestItem request, JsonObject o)
    {
        switch (request)
        {
            case HttpRequestItem h:
                h.Method = Str(o, "method") ?? h.Method; h.Url = Str(o, "url") ?? h.Url;
                h.Headers = ReadHeaders(o) ?? h.Headers; h.Body.Content = o.ContainsKey("body") ? Str(o, "body") : h.Body.Content;
                break;
            case SseRequestItem s:
                s.Method = Str(o, "method") ?? s.Method; s.Url = Str(o, "url") ?? s.Url;
                s.Headers = ReadHeaders(o) ?? s.Headers; s.Body.Content = o.ContainsKey("body") ? Str(o, "body") : s.Body.Content;
                break;
            case GraphQlRequestItem g:
                g.Url = Str(o, "url") ?? g.Url; g.Headers = ReadHeaders(o) ?? g.Headers;
                g.Query = Str(o, "query") ?? g.Query; g.VariablesJson = Str(o, "variables") ?? g.VariablesJson;
                break;
            case WebSocketRequestItem w:
                w.Url = Str(o, "url") ?? w.Url; w.Headers = ReadHeaders(o) ?? w.Headers; w.Message = Str(o, "body") ?? w.Message;
                break;
            case GrpcRequestItem r:
                r.Url = Str(o, "url") ?? r.Url; r.Metadata = ReadHeaders(o) ?? r.Metadata; r.Body = Str(o, "body") ?? r.Body;
                break;
            case McpRequestItem m:
                m.Url = Str(o, "url") ?? m.Url; m.Headers = ReadHeaders(o) ?? m.Headers; m.ArgumentsJson = Str(o, "body") ?? m.ArgumentsJson;
                break;
        }
    }

    public static JsonObject ToJson(RequestResult result)
    {
        JsonObject headers = new();
        foreach (ResponseHeader h in result.Headers)
            headers[h.Name.ToLowerInvariant()] = headers[h.Name.ToLowerInvariant()] is JsonNode prev ? prev.GetValue<string>() + ", " + h.Value : h.Value;
        JsonArray messages = new();
        foreach (StreamMessage m in result.Messages) messages.Add(m.Content);
        return new JsonObject
        {
            ["status"] = result.StatusCode,
            ["statusText"] = result.StatusLabel ?? result.ReasonPhrase,
            ["ok"] = result.IsSuccess,
            ["error"] = result.Error,
            ["headers"] = headers,
            ["body"] = System.Text.Encoding.UTF8.GetString(result.Body),
            ["time"] = result.Elapsed.TotalMilliseconds,
            ["messages"] = messages,
        };
    }

    private static JsonObject Headers(Dictionary<string, string> headers)
    {
        JsonObject o = new();
        foreach ((string k, string v) in headers) o[k] = v;
        return o;
    }

    private static Dictionary<string, string>? ReadHeaders(JsonObject o)
    {
        if (o["headers"] is not JsonObject h) return null;
        Dictionary<string, string> result = new();
        foreach ((string k, JsonNode? v) in h)
            if (v is not null) result[k] = v is JsonValue jv && jv.TryGetValue(out string? s) ? s : v.ToJsonString();
        return result;
    }

    private static string? Str(JsonObject o, string key) => o[key] switch
    {
        null => null,
        JsonValue v when v.TryGetValue(out string? s) => s,
        JsonNode n => n.ToJsonString(),
    };
}
