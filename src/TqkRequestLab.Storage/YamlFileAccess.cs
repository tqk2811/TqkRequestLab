using System.Text;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TqkRequestLab.Storage;

/// <summary>
/// Đọc/ghi một file YAML. Khoá camelCase, bỏ giá trị null và collection rỗng để diff gọn.
/// Ghi giữ kiểu xuống dòng của file đang có (file mới dùng <see cref="Environment.NewLine"/>)
/// và bỏ qua nếu nội dung không đổi, để không đụng mtime vô ích.
/// </summary>
public class YamlFileAccess
{
    private static readonly UTF8Encoding _utf8NoBom = new(false);

    private readonly ISerializer _serializer = new SerializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull | DefaultValuesHandling.OmitEmptyCollections)
        .DisableAliases()
        .Build();

    private readonly IDeserializer _deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    /// <summary>
    /// Phát NGAY TRƯỚC khi ghi một file (đường dẫn đầy đủ). Sự kiện của <see cref="FileSystemWatcher"/> chạy trên thread khác
    /// và có thể tới trước khi <see cref="FileWritten"/> kịp phát, nên phía theo dõi phải đánh dấu file từ lúc này.
    /// </summary>
    public event Action<string>? FileWriting;

    /// <summary>Phát sau khi thật sự ghi một file (đường dẫn đầy đủ).</summary>
    public event Action<string>? FileWritten;

    public T? Deserialize<T>(string yaml) => _deserializer.Deserialize<T>(yaml);

    public T? Read<T>(string path) => Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));

    public string Serialize<T>(T value) => _serializer.Serialize(value!);

    /// <returns>true nếu file được ghi (nội dung khác bản trên đĩa).</returns>
    public bool Write<T>(string path, T value)
    {
        string text = Serialize(value);
        string newLine = Environment.NewLine;
        string? existing = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
        if (existing is not null)
            newLine = existing.Contains("\r\n") ? "\r\n" : existing.Contains('\n') ? "\n" : newLine;
        text = NormalizeNewLines(text, newLine);
        if (existing == text) return false;

        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        RaiseFileWriting(path);
        File.WriteAllText(path, text, _utf8NoBom);
        FileWritten?.Invoke(Path.GetFullPath(path));
        return true;
    }

    internal void RaiseFileWriting(string path) => FileWriting?.Invoke(Path.GetFullPath(path));

    internal void RaiseFileWritten(string path) => FileWritten?.Invoke(Path.GetFullPath(path));

    internal static string NormalizeNewLines(string text, string newLine)
        => text.Replace("\r\n", "\n").Replace("\n", newLine);
}
