using System.Text;
using System.Text.Json;
using TqkRequestLab.Automation.OAuth2.Interfaces;
using TqkRequestLab.Automation.OAuth2.Models;

namespace TqkRequestLab.Automation.OAuth2;

/// <summary>
/// Lưu token vào một file JSON (mặc định <c>&lt;workspace&gt;/.trl/oauth2-tokens.json</c>; <c>.trl/</c> luôn nằm trong .gitignore).
/// Đọc lại file mỗi lần để app và CLI chạy cùng lúc thấy token của nhau.
/// </summary>
public class FileOAuth2TokenStore : IOAuth2TokenStore
{
    public const string DefaultFileName = "oauth2-tokens.json";

    private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Lock _lock = new();

    public FileOAuth2TokenStore(string path)
    {
        _path = path;
    }

    /// <summary>Store của workspace: <c>.trl/oauth2-tokens.json</c>.</summary>
    public static FileOAuth2TokenStore ForWorkspace(string workspaceRoot)
        => new(Path.Combine(workspaceRoot, ".trl", DefaultFileName));

    public OAuth2Token? Get(string key)
    {
        lock (_lock) return ReadAll().GetValueOrDefault(key);
    }

    public void Set(string key, OAuth2Token? token)
    {
        lock (_lock)
        {
            Dictionary<string, OAuth2Token> all = ReadAll();
            if (token is null) all.Remove(key);
            else all[key] = token;
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(all, _json), new UTF8Encoding(false));
        }
    }

    private Dictionary<string, OAuth2Token> ReadAll()
    {
        if (!File.Exists(_path)) return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, OAuth2Token>>(File.ReadAllText(_path)) ?? new();
        }
        catch (JsonException)
        {
            // File hỏng thì coi như chưa có token; lần lấy token sau ghi đè file.
            return new();
        }
    }
}
