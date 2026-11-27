using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using TqkRequestLab.Wpf.Settings.Models;

namespace TqkRequestLab.Wpf.Settings;

/// <summary>Đọc/ghi <c>%AppData%\TqkRequestLab\settings.json</c>. File hỏng hoặc thiếu thì dùng mặc định.</summary>
public class UserSettingsStore
{
    private static readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _path;

    public UserSettingsStore()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TqkRequestLab", "settings.json"))
    {
    }

    public UserSettingsStore(string path)
    {
        _path = path;
    }

    public UserSettings Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(_path), _json) ?? new UserSettings()
                : new UserSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new UserSettings();
        }
    }

    public void Save(UserSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(settings, _json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Không lưu được cài đặt thì bỏ qua: không đáng chặn người dùng.
        }
    }
}
