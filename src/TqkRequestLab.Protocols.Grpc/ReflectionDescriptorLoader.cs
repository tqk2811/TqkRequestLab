using Google.Protobuf;
using Google.Protobuf.Reflection;
using Grpc.Core;
using Grpc.Reflection.V1Alpha;
using TqkRequestLab.Protocols.Grpc.Models;

namespace TqkRequestLab.Protocols.Grpc;

/// <summary>Lấy mô tả service bằng gRPC Server Reflection (<c>grpc.reflection.v1alpha</c>). Không sở hữu <see cref="CallInvoker"/>.</summary>
public class ReflectionDescriptorLoader
{
    private readonly ServerReflection.ServerReflectionClient _client;

    public ReflectionDescriptorLoader(CallInvoker invoker)
    {
        _client = new ServerReflection.ServerReflectionClient(invoker);
    }

    public async Task<GrpcSchema> LoadAsync(Metadata? headers, CancellationToken cancellationToken)
    {
        using AsyncDuplexStreamingCall<ServerReflectionRequest, ServerReflectionResponse> call =
            _client.ServerReflectionInfo(headers, cancellationToken: cancellationToken);

        ServerReflectionResponse list = await AskAsync(call, new ServerReflectionRequest { ListServices = "" }, cancellationToken);
        DescriptorSetBuilder builder = new();
        foreach (ServiceResponse service in list.ListServicesResponse.Service)
        {
            if (service.Name.StartsWith("grpc.reflection.", StringComparison.Ordinal)) continue;
            AddFiles(builder, await AskAsync(call, new ServerReflectionRequest { FileContainingSymbol = service.Name }, cancellationToken));
        }

        // Server có thể không gửi kèm file được import; hỏi thêm theo tên tới khi đủ.
        for (int round = 0; round < 32; round++)
        {
            List<string> missing = builder.MissingDependencies();
            if (missing.Count == 0) break;
            foreach (string name in missing)
            {
                AddFiles(builder, await AskAsync(call, new ServerReflectionRequest { FileByFilename = name }, cancellationToken));
                if (!builder.Contains(name)) throw new GrpcSchemaException($"Server reflection did not return '{name}'.");
            }
        }
        await call.RequestStream.CompleteAsync();
        return builder.Build();
    }

    private static async Task<ServerReflectionResponse> AskAsync(
        AsyncDuplexStreamingCall<ServerReflectionRequest, ServerReflectionResponse> call,
        ServerReflectionRequest request, CancellationToken cancellationToken)
    {
        await call.RequestStream.WriteAsync(request, cancellationToken);
        if (!await call.ResponseStream.MoveNext(cancellationToken))
            throw new GrpcSchemaException("Server reflection stream ended unexpectedly.");
        ServerReflectionResponse response = call.ResponseStream.Current;
        if (response.MessageResponseCase == ServerReflectionResponse.MessageResponseOneofCase.ErrorResponse)
            throw new GrpcSchemaException($"Server reflection error {response.ErrorResponse.ErrorCode}: {response.ErrorResponse.ErrorMessage}");
        return response;
    }

    private static void AddFiles(DescriptorSetBuilder builder, ServerReflectionResponse response)
    {
        foreach (ByteString bytes in response.FileDescriptorResponse.FileDescriptorProto)
            builder.Add(FileDescriptorProto.Parser.ParseFrom(bytes));
    }
}
