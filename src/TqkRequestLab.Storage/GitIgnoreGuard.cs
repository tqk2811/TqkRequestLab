using System.Text;

namespace TqkRequestLab.Storage;

/// <summary>Đảm bảo <c>.gitignore</c> của workspace luôn chặn file secret và dữ liệu cục bộ.</summary>
public class GitIgnoreGuard
{
    /// <summary>Các dòng bắt buộc phải có.</summary>
    public static readonly IReadOnlyList<string> RequiredEntries =
    [
        WorkspaceLayout.SecretsFile,
        WorkspaceLayout.LocalDataDirectory + "/",
    ];

    private readonly string _rootPath;
    private readonly YamlFileAccess _files;

    public GitIgnoreGuard(string rootPath, YamlFileAccess files)
    {
        _rootPath = rootPath;
        _files = files;
    }

    public string GitIgnorePath => Path.Combine(_rootPath, WorkspaceLayout.GitIgnoreFile);

    /// <summary>Thêm dòng còn thiếu vào cuối file (tạo file nếu chưa có), giữ kiểu xuống dòng sẵn có.</summary>
    /// <returns>true nếu file bị sửa.</returns>
    public bool Ensure()
    {
        string path = GitIgnorePath;
        string existing = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : string.Empty;
        string newLine = existing.Contains("\r\n") ? "\r\n" : existing.Contains('\n') ? "\n" : Environment.NewLine;

        HashSet<string> present = existing
            .Split('\n')
            .Select(x => x.Trim())
            .Select(x => x.StartsWith('/') ? x[1..] : x)
            .ToHashSet(StringComparer.Ordinal);

        List<string> missing = RequiredEntries
            .Where(e => !present.Contains(e) && !present.Contains(e.TrimEnd('/')))
            .ToList();
        if (missing.Count == 0) return false;

        StringBuilder sb = new(existing);
        if (sb.Length > 0 && !existing.EndsWith('\n')) sb.Append(newLine);
        foreach (string entry in missing) sb.Append(entry).Append(newLine);
        _files.RaiseFileWriting(path);
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        _files.RaiseFileWritten(path);
        return true;
    }
}
