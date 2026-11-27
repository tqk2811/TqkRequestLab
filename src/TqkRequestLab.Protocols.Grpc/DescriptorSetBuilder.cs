using Google.Protobuf;
using Google.Protobuf.Reflection;
using TqkRequestLab.Protocols.Grpc.Models;

namespace TqkRequestLab.Protocols.Grpc;

/// <summary>
/// Gom các <see cref="FileDescriptorProto"/> rồi dựng <see cref="FileDescriptor"/> đã liên kết.
/// <see cref="FileDescriptor.BuildFromByteStrings(IEnumerable{ByteString})"/> đòi file phụ thuộc đứng trước nên phải sắp tô-pô.
/// </summary>
internal class DescriptorSetBuilder
{
    private readonly Dictionary<string, FileDescriptorProto> _files = new(StringComparer.Ordinal);

    public void Add(FileDescriptorProto file) => _files.TryAdd(file.Name, file);

    public bool Contains(string name) => _files.ContainsKey(name);

    /// <summary>Tên các file được import mà chưa có trong tập.</summary>
    public List<string> MissingDependencies()
        => _files.Values.SelectMany(f => f.Dependency).Where(d => !_files.ContainsKey(d)).Distinct().ToList();

    public GrpcSchema Build()
    {
        List<FileDescriptorProto> ordered = new();
        HashSet<string> visited = new(StringComparer.Ordinal);
        foreach (FileDescriptorProto f in _files.Values.OrderBy(x => x.Name, StringComparer.Ordinal)) Visit(f, visited, ordered);
        try
        {
            return new GrpcSchema(FileDescriptor.BuildFromByteStrings(ordered.Select(x => x.ToByteString())));
        }
        catch (Exception ex) when (ex is DescriptorValidationException or ArgumentException or InvalidOperationException)
        {
            throw new GrpcSchemaException("Invalid descriptors: " + ex.Message, ex);
        }
    }

    private void Visit(FileDescriptorProto file, HashSet<string> visited, List<FileDescriptorProto> ordered)
    {
        if (!visited.Add(file.Name)) return;
        foreach (string dep in file.Dependency)
        {
            if (!_files.TryGetValue(dep, out FileDescriptorProto? d))
                throw new GrpcSchemaException($"Missing imported file '{dep}' (needed by '{file.Name}').");
            Visit(d, visited, ordered);
        }
        ordered.Add(file);
    }
}
