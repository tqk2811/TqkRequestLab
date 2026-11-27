extern alias pbnet;
using Google.Protobuf.Reflection;
using TqkRequestLab.Protocols.Grpc.Models;
using PbSet = pbnet::Google.Protobuf.Reflection.FileDescriptorSet;

namespace TqkRequestLab.Protocols.Grpc;

/// <summary>
/// Phân tích file <c>.proto</c> lúc chạy bằng protobuf-net.Reflection (không cần protoc).
/// Import tìm trong <see cref="ImportPath"/>; các file <c>google/protobuf/*.proto</c> có sẵn trong thư viện.
/// </summary>
public class ProtoFileLoader
{
    public ProtoFileLoader(string importPath)
    {
        ImportPath = Path.GetFullPath(importPath);
    }

    public string ImportPath { get; }

    /// <param name="files">Đường dẫn tương đối với <see cref="ImportPath"/>, hoặc tuyệt đối nằm trong <see cref="ImportPath"/>.</param>
    public GrpcSchema Load(IEnumerable<string> files)
    {
        // Lệnh import bên trong .proto cũng chỉ được đọc file trong ImportPath (vd "../x.proto" bị chặn).
        PbSet set = new() { FileSystem = new ImportPathFileSystem(ImportPath) };
        set.AddImportPath(ImportPath);
        int count = 0;
        try
        {
            foreach (string file in files)
            {
                string relative = ToRelative(file);
                if (!set.Add(relative, true))
                    throw new GrpcSchemaException($"Proto file not found: {Path.Combine(ImportPath, relative)}");
                count++;
            }
            if (count == 0) throw new GrpcSchemaException("No proto file selected.");
            set.Process();
        }
        catch (ArgumentException ex)
        {
            // protobuf-net ném ArgumentException khi đường import thoát ra ngoài (đường "rooted" sau khi ghép).
            throw new GrpcSchemaException($"Proto import is outside import path '{ImportPath}': {ex.Message}", ex);
        }
        var errors = set.GetErrors().Where(e => e.IsError).ToList();
        if (errors.Count > 0)
            throw new GrpcSchemaException(string.Join(Environment.NewLine, errors.Select(e => e.ToString())));

        using MemoryStream ms = new();
        ProtoBuf.Serializer.Serialize(ms, set);
        FileDescriptorSet parsed = FileDescriptorSet.Parser.ParseFrom(ms.ToArray());
        DescriptorSetBuilder builder = new();
        foreach (FileDescriptorProto f in parsed.File) builder.Add(f);
        return builder.Build();
    }

    /// <summary>Liệt kê mọi file <c>.proto</c> trong <see cref="ImportPath"/> (đường dẫn tương đối, dấu <c>/</c>).</summary>
    public IReadOnlyList<string> ListProtoFiles()
    {
        if (!Directory.Exists(ImportPath)) return [];
        return Directory.EnumerateFiles(ImportPath, "*.proto", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(ImportPath, p).Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private string ToRelative(string file)
    {
        // Cả đường dẫn tương đối cũng chuẩn hoá rồi kiểm: "../x.proto" từ file workspace không được đọc file ngoài thư mục protos.
        string full = Path.GetFullPath(Path.Combine(ImportPath, file.Replace('\\', '/')));
        string rel = Path.GetRelativePath(ImportPath, full);
        if (rel == ".." || rel.StartsWith("../", StringComparison.Ordinal) || rel.StartsWith("..\\", StringComparison.Ordinal) || Path.IsPathRooted(rel))
            throw new GrpcSchemaException($"Proto file '{file}' is outside import path '{ImportPath}'.");
        return rel.Replace('\\', '/');
    }
}
