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
        // Khoá liên tiến trình (app và CLI cùng workspace): đọc-sửa-ghi không được xen nhau, không thì mất token của bên kia.
        string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())))[..32];
        _mutexName = @"Local\TqkRequestLab-oauth2-" + key;
    }

    private readonly string _mutexName;

    private T WithFileLock<T>(Func<T> action)
    {
        using Mutex mutex = new(false, _mutexName);
        try
        {
            mutex.WaitOne();
        }
        catch (AbandonedMutexException)
        {
            // Tiến trình kia chết khi đang giữ khoá: file vẫn nguyên vẹn nhờ ghi atomic, lấy khoá dùng tiếp.
        }
        try
        {
            return action();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    /// <summary>Store của workspace: <c>.trl/oauth2-tokens.json</c>.</summary>
    public static FileOAuth2TokenStore ForWorkspace(string workspaceRoot)
        => new(Path.Combine(workspaceRoot, ".trl", DefaultFileName));

    public OAuth2Token? Get(string key)
    {
        lock (_lock) return WithFileLock(() => ReadAll().GetValueOrDefault(key));
    }

    public void Set(string key, OAuth2Token? token)
    {
        lock (_lock) WithFileLock(() => SetCore(key, token));
    }

    private bool SetCore(string key, OAuth2Token? token)
    {
        Dictionary<string, OAuth2Token> all = ReadAll();
        if (token is null) all.Remove(key);
        else all[key] = token;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // Ghi ra file tạm cùng thư mục rồi thay thế: tiến trình khác (app/CLI) đọc giữa chừng không thấy file cụt.
        string temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(all, _json), new UTF8Encoding(false));
            Retry(() => File.Move(temp, _path, overwrite: true));
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
        return true;
    }

    private Dictionary<string, OAuth2Token> ReadAll()
    {
        string? text = null;
        Retry(() => text = File.Exists(_path) ? File.ReadAllText(_path) : null);
        if (text is null) return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, OAuth2Token>>(text) ?? new();
        }
        catch (JsonException)
        {
            // File hỏng thì coi như chưa có token; lần lấy token sau ghi đè file.
            return new();
        }
    }

    /// <summary>Trên Windows, đọc đúng lúc file đang được thay (hoặc thay khi đang có người đọc) ném lỗi chia sẻ; thử lại vài lần.</summary>
    private static void Retry(Action action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 20)
            {
                Thread.Sleep(2 + attempt * 2);
            }
        }
    }
}
