using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TqkRequestLab.Tests.Grpc.Generated;

namespace TqkRequestLab.Tests.Grpc;

/// <summary>Server gRPC thật (Kestrel, h2c, cổng ngẫu nhiên) chạy trong process test, có bật Server Reflection.</summary>
public sealed class GrpcTestServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private GrpcTestServer(WebApplication app, string address)
    {
        _app = app;
        Address = address;
    }

    public string Address { get; }

    public static async Task<GrpcTestServer> StartAsync(bool reflection = true)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(System.Net.IPAddress.Loopback, 0, o => o.Protocols = HttpProtocols.Http2));
        builder.Services.AddGrpc();
        if (reflection) builder.Services.AddGrpcReflection();
        WebApplication app = builder.Build();
        app.MapGrpcService<TesterService>();
        if (reflection) app.MapGrpcReflectionService();
        await app.StartAsync();
        string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new GrpcTestServer(app, address);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private sealed class TesterService : Tester.TesterBase
    {
        public override Task<EchoReply> Echo(EchoRequest request, ServerCallContext context)
            => Task.FromResult(new EchoReply { Echo = request, Metadata = context.RequestHeaders.GetValue("x-test") ?? string.Empty });

        public override async Task Count(CountRequest request, IServerStreamWriter<EchoReply> responseStream, ServerCallContext context)
        {
            for (int i = 1; i <= request.Count; i++)
                await responseStream.WriteAsync(new EchoReply { Echo = new EchoRequest { Message = $"#{i}" } });
        }

        public override async Task<Number> Sum(IAsyncStreamReader<Number> requestStream, ServerCallContext context)
        {
            long total = 0;
            await foreach (Number n in requestStream.ReadAllAsync()) total += n.Value;
            return new Number { Value = total };
        }

        public override async Task Chat(IAsyncStreamReader<EchoRequest> requestStream, IServerStreamWriter<EchoReply> responseStream, ServerCallContext context)
        {
            await foreach (EchoRequest r in requestStream.ReadAllAsync())
                await responseStream.WriteAsync(new EchoReply { Echo = new EchoRequest { Message = "re: " + r.Message } });
        }

        public override Task<EchoReply> Fail(EchoRequest request, ServerCallContext context)
            => throw new RpcException(new Status(StatusCode.NotFound, "nothing here"), new Metadata { { "x-reason", "test" } });
    }
}
