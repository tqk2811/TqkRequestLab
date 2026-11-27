using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Helpers;

/// <summary>
/// Tách giá trị nhạy cảm khỏi request/folder vừa nhập vào <see cref="ImportedCollection.Secrets"/>, thay bằng <c>{{tên}}</c>:
/// mật khẩu Basic, token Bearer, giá trị API key, client secret OAuth2, header <c>Authorization</c>/<c>Proxy-Authorization</c>/<c>Cookie</c>,
/// và tham số query mang khoá (<c>api_key</c>, <c>access_token</c>, <c>token</c>...; biến đặt theo tên tham số).
/// Giá trị đã là biến (có <c>{{</c>) thì giữ nguyên. Cùng một giá trị dùng chung một biến.
/// Tên biến secret tránh mọi tên biến công khai (folder/request/environment của collection và tên phía gọi đưa vào),
/// vì secret xếp cuối trong thứ tự thay biến nên biến công khai cùng tên sẽ che mất nó.
/// </summary>
internal class SecretExtractor
{
    private static readonly (string Header, string Variable)[] _headers =
    [
        ("Authorization", "authorization"),
        ("Proxy-Authorization", "proxyAuthorization"),
        ("Cookie", "cookie"),
    ];

    /// <summary>Tên tham số query thường chở khoá/token (so không phân biệt hoa thường).</summary>
    private static readonly HashSet<string> _secretQueryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "api_key", "apikey", "api-key", "key", "access_token", "accesstoken", "token", "auth", "auth_token", "id_token",
        "refresh_token", "client_secret", "secret", "password", "sig", "signature",
    };

    private readonly ImportedCollection _collection;
    private readonly HashSet<string> _reserved;

    /// <param name="reservedNames">Tên biến công khai đã có ở nơi nhận (workspace, environment hiện có).</param>
    public SecretExtractor(ImportedCollection collection, IEnumerable<string>? reservedNames = null)
    {
        _collection = collection;
        _reserved = CollectPublicNames(collection);
        if (reservedNames is not null) _reserved.UnionWith(reservedNames);
    }

    /// <summary>Tên biến công khai trong collection: biến folder, biến request, biến environment.</summary>
    public static HashSet<string> CollectPublicNames(ImportedCollection collection)
    {
        HashSet<string> names = new();
        void Walk(ImportedFolder f)
        {
            names.UnionWith(f.Settings.Variables.Keys);
            foreach (HttpRequestItem r in f.Requests) names.UnionWith(r.Variables.Keys);
            foreach (ImportedFolder sub in f.Folders) Walk(sub);
        }
        Walk(collection.Root);
        foreach (EnvironmentSettings env in collection.Environments) names.UnionWith(env.Variables.Keys);
        return names;
    }

    public void Apply() => Walk(_collection.Root);

    private void Walk(ImportedFolder folder)
    {
        Process(folder.Settings.Auth, folder.Settings.Headers);
        foreach (HttpRequestItem request in folder.Requests)
        {
            Process(request.Auth, request.Headers);
            request.Url = ProcessQuery(request.Url);
        }
        foreach (ImportedFolder sub in folder.Folders) Walk(sub);
    }

    private void Process(AuthSettings auth, Dictionary<string, string> headers)
    {
        switch (auth.Type)
        {
            case AuthType.Basic:
                auth.Password = Move(auth.Password, "password");
                break;
            case AuthType.Bearer:
                auth.Token = Move(auth.Token, "token");
                break;
            case AuthType.ApiKey:
                auth.Value = Move(auth.Value, "apiKey");
                break;
            case AuthType.OAuth2:
                auth.ClientSecret = Move(auth.ClientSecret, "clientSecret");
                break;
        }
        foreach ((string header, string variable) in _headers)
        {
            string? key = headers.Keys.FirstOrDefault(k => string.Equals(k, header, StringComparison.OrdinalIgnoreCase));
            if (key is not null) headers[key] = Move(headers[key], variable)!;
        }
    }

    /// <summary>Thay giá trị của tham số query nhạy cảm bằng biến; giữ nguyên thứ tự, fragment và các tham số khác.</summary>
    private string ProcessQuery(string url)
    {
        int q = url.IndexOf('?');
        if (q < 0) return url;
        int hash = url.IndexOf('#', q);
        string query = hash < 0 ? url[(q + 1)..] : url[(q + 1)..hash];
        string fragment = hash < 0 ? string.Empty : url[hash..];
        string[] parts = query.Split('&');
        for (int i = 0; i < parts.Length; i++)
        {
            int eq = parts[i].IndexOf('=');
            if (eq <= 0) continue;
            string name = parts[i][..eq];
            string decoded = Uri.UnescapeDataString(name);
            if (!_secretQueryNames.Contains(decoded)) continue;
            string variable = new(decoded.Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '_').ToArray());
            parts[i] = name + "=" + Move(parts[i][(eq + 1)..], variable);
        }
        return url[..(q + 1)] + string.Join('&', parts) + fragment;
    }

    private string? Move(string? value, string baseName)
    {
        if (string.IsNullOrEmpty(value) || value.Contains("{{", StringComparison.Ordinal)) return value;
        string? existing = _collection.Secrets.FirstOrDefault(kv => kv.Value == value).Key;
        if (existing is not null) return "{{" + existing + "}}";
        string name = baseName;
        for (int i = 2; _collection.Secrets.ContainsKey(name) || _reserved.Contains(name); i++) name = baseName + i;
        _collection.Secrets[name] = value;
        return "{{" + name + "}}";
    }
}
