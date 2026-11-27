using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Helpers;

/// <summary>
/// Tách giá trị nhạy cảm khỏi request/folder vừa nhập vào <see cref="ImportedCollection.Secrets"/>, thay bằng <c>{{tên}}</c>:
/// mật khẩu Basic, token Bearer, giá trị API key, header <c>Authorization</c>/<c>Proxy-Authorization</c>/<c>Cookie</c>.
/// Giá trị đã là biến (có <c>{{</c>) thì giữ nguyên. Cùng một giá trị dùng chung một biến.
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

    public SecretExtractor(ImportedCollection collection)
    {
        _collection = collection;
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
        for (int i = 2; _collection.Secrets.ContainsKey(name); i++) name = baseName + i;
        _collection.Secrets[name] = value;
        return "{{" + name + "}}";
    }
}
