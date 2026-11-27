using System.Text.Json;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Protocols.Http.GraphQl;

/// <summary>
/// Gửi <see cref="GraphQlRequestItem"/> thành HTTP POST JSON qua một <see cref="HttpRequestExecutor"/>.
/// Executor HTTP nhận từ ngoài, KHÔNG dispose hộ.
/// </summary>
public sealed class GraphQlRequestExecutor : IRequestExecutor
{
    private readonly HttpRequestExecutor _http;

    public GraphQlRequestExecutor(HttpRequestExecutor http)
    {
        _http = http;
    }

    public string Kind => GraphQlRequestItem.KindName;

    public async Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (context.Request is not GraphQlRequestItem request)
            throw new ArgumentException($"Expected {nameof(GraphQlRequestItem)}.", nameof(context));

        HttpRequestItem http;
        try
        {
            http = ToHttp(request, context.Variables);
        }
        catch (JsonException ex)
        {
            return new RequestResult { Error = "Invalid GraphQL variables: " + ex.Message };
        }
        RequestResult result = await _http.ExecuteAsync(context with { Request = http }, cancellationToken);
        if (result.Error is not null || result.StatusCode is not (>= 200 and < 300)) return result;

        // HTTP 200 kèm mảng "errors" khác rỗng là lỗi GraphQL; vẫn trả body để xem.
        bool hasErrors = false;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(result.Body);
            hasErrors = doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("errors", out JsonElement errors)
                && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0;
        }
        catch (JsonException)
        {
        }
        return hasErrors ? Copy(result, false, "GraphQL errors") : result;
    }

    /// <summary>Thay biến trong query/variables/operationName rồi dựng request HTTP POST JSON (header/auth giữ nguyên để builder thay biến).</summary>
    public static HttpRequestItem ToHttp(GraphQlRequestItem request, IVariableResolver variables)
    {
        string payload = GraphQlRequestItem.BuildPayload(
            variables.Resolve(request.Query),
            variables.Resolve(request.VariablesJson),
            request.OperationName is null ? null : variables.Resolve(request.OperationName));
        HttpRequestItem http = request.ToHttpRequest();
        // Thân đã thay biến (trước khi mã hoá JSON); đánh dấu để builder không thay lần hai.
        http.Body = new RequestBody { Type = Core.Enums.BodyType.Json, Content = payload, IsResolved = true };
        if (!http.Headers.Keys.Any(k => string.Equals(k, "Accept", StringComparison.OrdinalIgnoreCase)))
            http.Headers["Accept"] = "application/graphql-response+json, application/json";
        return http;
    }

    /// <summary>Bản sao đủ mọi trường của <see cref="RequestResult"/>, chỉ đổi nhãn và cờ thành công.</summary>
    private static RequestResult Copy(RequestResult r, bool success, string label) => new()
    {
        Error = r.Error,
        Trailers = r.Trailers,
        Messages = r.Messages,
        StatusCode = r.StatusCode,
        ReasonPhrase = r.ReasonPhrase,
        Headers = r.Headers,
        Body = r.Body,
        ContentType = r.ContentType,
        TimeToHeaders = r.TimeToHeaders,
        Elapsed = r.Elapsed,
        SentRequestLine = r.SentRequestLine,
        StatusLabel = $"{r.StatusCode} {label}",
        IsSuccess = success,
    };
}
