extern alias pbnet;
using PbFileSystem = pbnet::Google.Protobuf.Reflection.IFileSystem;

namespace TqkRequestLab.Protocols.Grpc;

/// <summary>
/// Hệ thống file cho protobuf-net chỉ cho đọc file nằm trong thư mục gốc (<c>grpc/protos</c>);
/// file ngoài coi như không tồn tại, nên <c>import "../x.proto"</c> không đọc được file ngoài workspace.
/// Symlink/junction (ở file hoặc thư mục cha) trỏ ra ngoài gốc cũng bị chặn: đường dẫn được xét theo đích thật.
/// </summary>
internal sealed class ImportPathFileSystem : PbFileSystem
{
    private const int MaxLinkDepth = 16;

    private readonly string _root;

    public ImportPathFileSystem(string root)
    {
        _root = Path.GetFullPath(root);
    }

    public bool Exists(string path) => IsInside(path) && File.Exists(path);

    public TextReader? OpenText(string path) => IsInside(path) ? File.OpenText(path) : null;

    private bool IsInside(string path) => IsInside(Path.GetFullPath(path), 0);

    private bool IsInside(string full, int depth)
    {
        if (!IsUnderRoot(full) || depth > MaxLinkDepth) return false;
        try
        {
            // Xét từng thành phần từ file lên tới (không gồm) thư mục gốc; thành phần nào là link thì đích của nó cũng phải ở trong gốc.
            for (string? current = full; current is not null && IsUnderRoot(current) && !IsRoot(current); current = Path.GetDirectoryName(current))
            {
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.LinkTarget is null) continue;
                FileSystemInfo? target = info.ResolveLinkTarget(returnFinalTarget: true);
                if (target is null || !IsInside(Path.GetFullPath(target.FullName), depth + 1)) return false;
            }
        }
        catch (IOException)
        {
            return false; // vòng link, link hỏng
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        return true;
    }

    private bool IsRoot(string full) => string.Equals(Path.TrimEndingDirectorySeparator(full), Path.TrimEndingDirectorySeparator(_root), StringComparison.OrdinalIgnoreCase);

    private bool IsUnderRoot(string full)
    {
        string rel = Path.GetRelativePath(_root, full);
        return rel != ".." && !rel.StartsWith("../", StringComparison.Ordinal) && !rel.StartsWith("..\\", StringComparison.Ordinal) && !Path.IsPathRooted(rel);
    }
}
