using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Protocols.Http.GraphQl;

/// <summary>Gửi truy vấn introspection tới endpoint của một <see cref="GraphQlRequestItem"/> (cùng header/auth) để lấy schema gợi ý.</summary>
public sealed class GraphQlIntrospector
{
    /// <summary>Truy vấn rút gọn: chỉ tên type, field, input field và type ref lồng tối đa 4 tầng.</summary>
    public const string Query = """
        query IntrospectionQuery {
          __schema {
            queryType { name }
            mutationType { name }
            subscriptionType { name }
            types {
              kind name
              fields(includeDeprecated: true) { name description type { ...TypeRef } }
              inputFields { name description type { ...TypeRef } }
            }
          }
        }
        fragment TypeRef on __Type {
          kind name
          ofType { kind name ofType { kind name ofType { kind name ofType { kind name } } } }
        }
        """;

    private readonly GraphQlRequestExecutor _executor;

    /// <param name="executor">Không bị dispose.</param>
    public GraphQlIntrospector(GraphQlRequestExecutor executor)
    {
        _executor = executor;
    }

    /// <param name="context">Context của request GraphQL đang sửa (đã gộp kế thừa); chỉ dùng url/header/auth/biến.</param>
    /// <exception cref="GraphQlIntrospectionException">Không gửi được, server từ chối, hoặc response không có schema.</exception>
    public async Task<GraphQlSchema> LoadAsync(RequestExecutionContext context, CancellationToken cancellationToken)
    {
        if (context.Request is not GraphQlRequestItem source)
            throw new ArgumentException($"Expected {nameof(GraphQlRequestItem)}.", nameof(context));
        GraphQlRequestItem probe = (GraphQlRequestItem)source.Clone();
        probe.Query = Query;
        probe.VariablesJson = string.Empty;
        probe.OperationName = "IntrospectionQuery";

        RequestResult result = await _executor.ExecuteAsync(context with { Request = probe, OnMessage = null }, cancellationToken);
        if (result.Error is not null) throw new GraphQlIntrospectionException(result.Error);
        if (result.StatusCode is not (>= 200 and < 300))
            throw new GraphQlIntrospectionException($"HTTP {result.StatusCode} {result.ReasonPhrase}");
        try
        {
            return GraphQlSchema.Parse(result.Body);
        }
        catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException)
        {
            throw new GraphQlIntrospectionException(ex.Message);
        }
    }
}
