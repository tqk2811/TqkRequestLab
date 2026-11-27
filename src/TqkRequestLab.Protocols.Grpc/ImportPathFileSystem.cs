extern alias pbnet;
using PbFileSystem = pbnet::Google.Protobuf.Reflection.IFileSystem;

namespace TqkRequestLab.Protocols.Grpc;

/// <summary>
/// Hệ thống file cho protobuf-net chỉ cho đọc file nằm trong thư mục gốc (<c>grpc/protos</c>);
/// file ngoài coi như không tồn tại, nên <c>import "../x.proto"</c> không đọc được file ngoài workspace.
/// </summary>
internal sealed class ImportPathFileSystem : PbFileSystem
{
    private readonly string _root;

    public ImportPathFileSystem(string root)
    {
        _root = Path.GetFullPath(root);
    }

    public bool Exists(string path) => IsInside(path) && File.Exists(path);

    public TextReader? OpenText(string path) => IsInside(path) ? File.OpenText(path) : null;

    private bool IsInside(string path)
    {
        string rel = Path.GetRelativePath(_root, Path.GetFullPath(path));
        return rel != ".." && !rel.StartsWith("../", StringComparison.Ordinal) && !rel.StartsWith("..\\", StringComparison.Ordinal) && !Path.IsPathRooted(rel);
    }
}
