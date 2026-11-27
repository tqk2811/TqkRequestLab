using System.Text.Json;
using System.Text.Json.Nodes;
using TqkRequestLab.Core.Enums;

namespace TqkRequestLab.Core.Models;

/// <summary>Request GraphQL qua HTTP POST JSON (<c>query</c>, <c>variables</c>, <c>operationName</c>).</summary>
/// <remarks>Đã cân nhắc gom Url/Headers/Auth với các loại HTTP khác; xem ghi chú ở <see cref="WebSocketRequestItem"/>.</remarks>
public class GraphQlRequestItem : RequestItem
{
    public const string KindName = "graphql";

    public override string Kind => KindName;

    public string Url { get; set; } = string.Empty;

    public Dictionary<string, string> Headers { get; set; } = new();

    public AuthSettings Auth { get; set; } = new();

    public string Query { get; set; } = string.Empty;

    /// <summary>Biến GraphQL dạng object JSON; rỗng là không gửi.</summary>
    public string VariablesJson { get; set; } = string.Empty;

    public string? OperationName { get; set; }

    public override RequestItem Clone() => new GraphQlRequestItem
    {
        Name = Name,
        Order = Order,
        Variables = new(Variables),
        Scripts = Scripts.Clone(),
        Url = Url,
        Headers = new(Headers),
        Auth = Auth.Clone(),
        Query = Query,
        VariablesJson = VariablesJson,
        OperationName = OperationName,
    };

    /// <summary>
    /// Thân JSON gửi đi. <c>variables</c> không phải JSON hợp lệ thì ném <see cref="JsonException"/>
    /// (chuỗi còn <c>{{biến}}</c> thì phía gọi thay biến trước).
    /// </summary>
    public static string BuildPayload(string query, string? variablesJson, string? operationName)
    {
        JsonObject payload = new() { ["query"] = query };
        if (!string.IsNullOrWhiteSpace(variablesJson))
        {
            JsonNode? vars = JsonNode.Parse(variablesJson);
            if (vars is not null and not JsonObject) throw new JsonException("GraphQL variables must be a JSON object.");
            payload["variables"] = vars;
        }
        if (!string.IsNullOrWhiteSpace(operationName)) payload["operationName"] = operationName.Trim();
        return payload.ToJsonString();
    }

    /// <summary>Request HTTP POST JSON tương đương, để xuất ra định dạng chỉ có HTTP (chuỗi vẫn còn biến).</summary>
    public HttpRequestItem ToHttpRequest()
    {
        string body;
        try
        {
            body = BuildPayload(Query, VariablesJson, OperationName);
        }
        catch (JsonException)
        {
            // Biến chưa phải JSON (vd còn {{biến}} ngoài chuỗi): giữ nguyên văn bản để người dùng sửa.
            body = "{\"query\":" + JsonSerializer.Serialize(Query) + ",\"variables\":" + VariablesJson + "}";
        }
        Dictionary<string, string> headers = new(Headers);
        if (!headers.Keys.Any(k => string.Equals(k, "Content-Type", StringComparison.OrdinalIgnoreCase)))
            headers["Content-Type"] = "application/json";
        return new HttpRequestItem
        {
            Name = Name,
            Order = Order,
            Variables = new(Variables),
            Scripts = Scripts.Clone(),
            Method = "POST",
            Url = Url,
            Headers = headers,
            Body = new RequestBody { Type = BodyType.Json, Content = body },
            Auth = Auth.Clone(),
        };
    }
}
