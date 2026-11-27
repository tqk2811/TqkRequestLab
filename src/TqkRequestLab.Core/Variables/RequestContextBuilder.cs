using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Core.Variables;

/// <summary>
/// Dựng <see cref="RequestExecutionContext"/> cho một request trong workspace:
/// <list type="bullet">
/// <item>Biến, ưu tiên cao xuống thấp: request &gt; folder (gần nhất trước) &gt; environment &gt; workspace &gt; secret của environment &gt; secret chung.</item>
/// <item>Header: gộp từ folder gốc xuống folder chứa rồi tới request; trùng tên (không phân biệt hoa thường) thì cấp gần hơn đè.</item>
/// <item>Auth: cấp gần nhất có kiểu khác <see cref="AuthType.Inherit"/>; không cấp nào đặt thì là <see cref="AuthType.None"/>.</item>
/// </list>
/// Secret xếp cuối để chỉ lấp chỗ trống: file environment/workspace đã có cùng tên thì giá trị đó thắng.
/// </summary>
public class RequestContextBuilder
{
    private readonly Workspace _workspace;

    public RequestContextBuilder(Workspace workspace)
    {
        _workspace = workspace;
    }

    /// <param name="request">Model đang sửa (có thể chưa lưu); không bị thay đổi.</param>
    /// <param name="folder">Folder chứa request (để lấy phần kế thừa).</param>
    /// <param name="environment">null nếu không chọn environment.</param>
    /// <param name="includeSecrets">false thì không lấy giá trị từ <c>.secrets.local.yaml</c>: biến chỉ có ở đó giữ nguyên <c>{{tên}}</c>
    /// (dùng khi chép request ra ngoài, vd Copy as cURL).</param>
    public RequestExecutionContext Build(RequestItem request, WorkspaceFolder folder, EnvironmentSettings? environment, bool includeSecrets = true)
    {
        RequestItem effective = request.Clone();
        IReadOnlyList<WorkspaceFolder> fullChain = folder.GetAncestorsFromRoot();
        IReadOnlyList<WorkspaceFolder> chain = HeaderChain(fullChain);

        if (effective is HttpRequestItem http)
        {
            http.Headers = MergeHeaders(chain, http.Headers);
            http.Auth = ResolveAuth(chain, http.Auth);
        }
        else if (effective is McpRequestItem mcp)
        {
            mcp.Headers = MergeHeaders(chain, mcp.Headers);
        }
        else if (effective is SseRequestItem sse)
        {
            sse.Headers = MergeHeaders(chain, sse.Headers);
            sse.Auth = ResolveAuth(chain, sse.Auth);
        }
        else if (effective is GraphQlRequestItem gql)
        {
            gql.Headers = MergeHeaders(chain, gql.Headers);
            gql.Auth = ResolveAuth(chain, gql.Auth);
        }
        else if (effective is WebSocketRequestItem ws)
        {
            ws.Headers = MergeHeaders(chain, ws.Headers);
            ws.Auth = ResolveAuth(chain, ws.Auth);
        }

        return new RequestExecutionContext(effective, CreateResolver(request, fullChain, environment, includeSecrets)) { WorkspaceRoot = _workspace.RootPath };
    }

    public VariableResolver CreateResolver(RequestItem? request, IReadOnlyList<WorkspaceFolder> chainFromRoot, EnvironmentSettings? environment,
        bool includeSecrets = true)
    {
        List<IReadOnlyDictionary<string, string>> scopes = new();
        if (request is not null) scopes.Add(request.Variables);
        for (int i = chainFromRoot.Count - 1; i >= 0; i--) scopes.Add(chainFromRoot[i].Settings.Variables);
        if (environment is not null) scopes.Add(environment.Variables);
        scopes.Add(_workspace.Settings.Variables);
        if (!includeSecrets) return new VariableResolver(scopes);
        if (environment is not null && _workspace.Secrets.Environments.TryGetValue(environment.Name, out Dictionary<string, string>? envSecrets))
            scopes.Add(envSecrets);
        scopes.Add(_workspace.Secrets.Variables);
        return new VariableResolver(scopes);
    }

    /// <summary>Bỏ các folder phía trên folder gần nhất có <see cref="WorkspaceFolder.InheritsHeadersAndAuth"/> = false.</summary>
    private static IReadOnlyList<WorkspaceFolder> HeaderChain(IReadOnlyList<WorkspaceFolder> chain)
    {
        for (int i = chain.Count - 1; i > 0; i--)
            if (!chain[i].InheritsHeadersAndAuth) return chain.Skip(i).ToList();
        return chain;
    }

    private static Dictionary<string, string> MergeHeaders(IReadOnlyList<WorkspaceFolder> chain, Dictionary<string, string> requestHeaders)
    {
        // Giữ tên header theo lần khai báo gần nhất nhưng so khớp không phân biệt hoa thường.
        Dictionary<string, KeyValuePair<string, string>> merged = new(StringComparer.OrdinalIgnoreCase);
        foreach (WorkspaceFolder f in chain)
            foreach ((string k, string v) in f.Settings.Headers) merged[k] = new(k, v);
        foreach ((string k, string v) in requestHeaders) merged[k] = new(k, v);
        return merged.Values.ToDictionary(x => x.Key, x => x.Value);
    }

    private static AuthSettings ResolveAuth(IReadOnlyList<WorkspaceFolder> chain, AuthSettings requestAuth)
    {
        if (requestAuth.Type != AuthType.Inherit) return requestAuth.Clone();
        for (int i = chain.Count - 1; i >= 0; i--)
            if (chain[i].Settings.Auth.Type != AuthType.Inherit) return chain[i].Settings.Auth.Clone();
        return new AuthSettings { Type = AuthType.None };
    }
}
