using Google.Protobuf.Reflection;

namespace TqkRequestLab.Protocols.Grpc.Models;

/// <summary>Tập service đã nạp (từ <c>.proto</c> hoặc Server Reflection). Bỏ qua service của chính reflection.</summary>
public class GrpcSchema
{
    public GrpcSchema(IReadOnlyList<FileDescriptor> files)
    {
        Files = files;
        Services = files.SelectMany(f => f.Services)
            .Where(s => !s.FullName.StartsWith("grpc.reflection.", StringComparison.Ordinal))
            .Select(s => new GrpcServiceInfo(s))
            .OrderBy(s => s.FullName, StringComparer.Ordinal)
            .ToList();
    }

    public IReadOnlyList<FileDescriptor> Files { get; }

    public IReadOnlyList<GrpcServiceInfo> Services { get; }

    public GrpcMethodInfo? FindMethod(string service, string method)
        => Services.FirstOrDefault(s => s.FullName == service)?.Methods.FirstOrDefault(m => m.Name == method);
}
