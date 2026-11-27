using Google.Protobuf.Reflection;

namespace TqkRequestLab.Protocols.Grpc.Models;

/// <summary>Một service đã nạp cùng các method.</summary>
public class GrpcServiceInfo
{
    public GrpcServiceInfo(ServiceDescriptor descriptor)
    {
        Descriptor = descriptor;
        Methods = descriptor.Methods.Select(m => new GrpcMethodInfo(m)).ToList();
    }

    public ServiceDescriptor Descriptor { get; }

    public string FullName => Descriptor.FullName;

    public IReadOnlyList<GrpcMethodInfo> Methods { get; }

    public override string ToString() => FullName;
}
