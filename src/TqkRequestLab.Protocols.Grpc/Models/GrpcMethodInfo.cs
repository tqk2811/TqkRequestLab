using Google.Protobuf.Reflection;
using Grpc.Core;

namespace TqkRequestLab.Protocols.Grpc.Models;

/// <summary>Một method của service, kèm mô tả message vào/ra.</summary>
public class GrpcMethodInfo
{
    public GrpcMethodInfo(MethodDescriptor descriptor)
    {
        Descriptor = descriptor;
    }

    public MethodDescriptor Descriptor { get; }

    public string Name => Descriptor.Name;

    public string ServiceName => Descriptor.Service.FullName;

    public MessageDescriptor InputType => Descriptor.InputType;

    public MessageDescriptor OutputType => Descriptor.OutputType;

    public MethodType MethodType => (Descriptor.IsClientStreaming, Descriptor.IsServerStreaming) switch
    {
        (false, false) => MethodType.Unary,
        (false, true) => MethodType.ServerStreaming,
        (true, false) => MethodType.ClientStreaming,
        _ => MethodType.DuplexStreaming,
    };

    /// <summary>Client gửi nhiều message (client streaming hoặc bidi).</summary>
    public bool IsClientStreaming => Descriptor.IsClientStreaming;

    public override string ToString() => Name;
}
