using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Helpers;

/// <summary>
/// Gộp header/auth kế thừa từ folder vào từng request, cho các định dạng phẳng không có khái niệm folder (HAR, <c>.http</c>).
/// Biến folder không gộp được vào chuỗi, phía gọi tự xử lý nếu cần.
/// </summary>
public static class RequestFlattener
{
    public static IEnumerable<(IReadOnlyList<string> Path, HttpRequestItem Request)> Flatten(ImportedFolder root)
        => Walk(root, [], [], new AuthSettings { Type = AuthType.None }, isRoot: true);

    private static IEnumerable<(IReadOnlyList<string>, HttpRequestItem)> Walk(
        ImportedFolder folder, List<string> path, Dictionary<string, string> headers, AuthSettings auth, bool isRoot)
    {
        List<string> myPath = isRoot ? path : [.. path, folder.Name];
        Dictionary<string, string> myHeaders = new(headers, StringComparer.OrdinalIgnoreCase);
        foreach ((string k, string v) in folder.Settings.Headers) myHeaders[k] = v;
        AuthSettings myAuth = folder.Settings.Auth.Type == AuthType.Inherit ? auth : folder.Settings.Auth;

        foreach (HttpRequestItem request in folder.Requests)
        {
            HttpRequestItem merged = (HttpRequestItem)request.Clone();
            Dictionary<string, string> all = new(myHeaders, StringComparer.OrdinalIgnoreCase);
            foreach ((string k, string v) in request.Headers) all[k] = v;
            merged.Headers = new Dictionary<string, string>(all);
            if (merged.Auth.Type == AuthType.Inherit) merged.Auth = myAuth.Clone();
            yield return (myPath, merged);
        }
        foreach (ImportedFolder sub in folder.Folders)
            foreach ((IReadOnlyList<string>, HttpRequestItem) item in Walk(sub, myPath, myHeaders, myAuth, isRoot: false))
                yield return item;
    }

    /// <summary>
    /// Đổi auth thành header/query thật cho định dạng không có auth riêng (Basic giữ nguyên dạng <c>user:pass</c> khi có biến).
    /// Trả về bản sao; auth của bản sao thành <see cref="AuthType.None"/>.
    /// </summary>
    public static HttpRequestItem ApplyAuth(HttpRequestItem request)
    {
        HttpRequestItem copy = (HttpRequestItem)request.Clone();
        AuthSettings auth = copy.Auth;
        bool hasAuthorization = copy.Headers.Keys.Any(k => string.Equals(k, "Authorization", StringComparison.OrdinalIgnoreCase));
        switch (auth.Type)
        {
            case AuthType.Basic when !hasAuthorization:
                string raw = $"{auth.Username}:{auth.Password}";
                copy.Headers["Authorization"] = raw.Contains("{{", StringComparison.Ordinal)
                    ? "Basic " + raw
                    : "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(raw));
                break;
            case AuthType.Bearer when !hasAuthorization:
                copy.Headers["Authorization"] = "Bearer " + auth.Token;
                break;
            case AuthType.ApiKey when !string.IsNullOrWhiteSpace(auth.Key):
                if (auth.In == ApiKeyLocation.Header) copy.Headers.TryAdd(auth.Key, auth.Value ?? string.Empty);
                else copy.Url += (copy.Url.Contains('?') ? "&" : "?") + Uri.EscapeDataString(auth.Key) + "=" + Uri.EscapeDataString(auth.Value ?? string.Empty);
                break;
        }
        copy.Auth = new AuthSettings { Type = AuthType.None };
        return copy;
    }
}
