using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Helpers;

/// <summary>
/// Tách giá trị nhạy cảm khỏi request/folder vừa nhập vào <see cref="ImportedCollection.Secrets"/>, thay bằng <c>{{tên}}</c>:
/// mật khẩu Basic, token Bearer, giá trị API key, header <c>Authorization</c>/<c>Proxy-Authorization</c>/<c>Cookie</c>.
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
        foreach (HttpRequestItem request in folder.Requests) Process(request.Auth, request.Headers);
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
        }
        foreach ((string header, string variable) in _headers)
        {
            string? key = headers.Keys.FirstOrDefault(k => string.Equals(k, header, StringComparison.OrdinalIgnoreCase));
            if (key is not null) headers[key] = Move(headers[key], variable)!;
        }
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
