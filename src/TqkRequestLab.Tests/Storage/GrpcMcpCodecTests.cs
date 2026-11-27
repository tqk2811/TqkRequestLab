using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.Storage;

public class GrpcMcpCodecTests
{
    [Fact]
    public void GrpcAndMcpFolders_AreLoadedIntoTree_AndProtosIsSkipped()
    {
        using TempDirectory dir = new();
        dir.Write("workspace.yaml", "name: W\n");
        dir.Write("requests/health.req.yaml", "kind: http\nname: Health\nurl: http://x\n");
        dir.Write("grpc/protos/greet.proto", "syntax = \"proto3\";\n");
        dir.Write("grpc/protos/nested/x.grpc.yaml", "kind: grpc\nname: ShouldNotLoad\n");
        dir.Write("grpc/say-hello.grpc.yaml",
            "kind: grpc\nname: Say hello\norder: 10\nurl: \"{{host}}\"\nsource: protoFiles\nprotoFiles:\n- greet.proto\nservice: greet.Greeter\nmethod: SayHello\nmetadata:\n  x-a: b\nbody: |\n  {\"name\": \"A\"}\n");
        dir.Write("mcp/local-server.mcp.yaml",
            "kind: mcp\nname: Local\ntransport: stdio\ncommand: node\nargs:\n- server.js\noperation: callTool\ntarget: echo\narguments: |\n  {\"text\": \"hi\"}\n");

        WorkspaceStore store = new(dir.Path);
        Workspace ws = store.Load();

        Assert.Empty(store.LoadErrors);
        Assert.Equal(["grpc", "mcp"], ws.Requests.Folders.Select(f => f.DisplayName));
        WorkspaceFolder grpc = ws.Requests.Folders[0];
        Assert.Empty(grpc.Folders);
        GrpcRequestItem g = Assert.IsType<GrpcRequestItem>(Assert.Single(grpc.Requests).Request);
        Assert.Equal(GrpcDescriptorSource.ProtoFiles, g.Source);
        Assert.Equal(["greet.proto"], g.ProtoFiles);
        Assert.Equal("greet.Greeter", g.Service);
        Assert.Equal("b", g.Metadata["x-a"]);
        Assert.Equal("{\"name\": \"A\"}\n", g.Body);

        McpRequestItem m = Assert.IsType<McpRequestItem>(Assert.Single(ws.Requests.Folders[1].Requests).Request);
        Assert.Equal(McpTransportType.Stdio, m.Transport);
        Assert.Equal(["server.js"], m.Arguments);
        Assert.Equal(McpOperation.CallTool, m.Operation);
        Assert.Equal("echo", m.Target);
        Assert.Equal(3, ws.EnumerateRequests().Count());
    }

    [Fact]
    public void Grpc_RoundTrip_IsStable()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        Workspace ws = store.Load();
        WorkspaceRequest created = store.CreateRequest(ws.Requests, new GrpcRequestItem
        {
            Name = "Say hello",
            Url = "https://localhost:5001",
            Service = "greet.Greeter",
            Method = "SayHello",
            Body = "{\n  \"name\": \"A\"\n}",
            Metadata = { ["authorization"] = "Bearer {{token}}" },
            IgnoreCertificateErrors = true,
            DeadlineSeconds = 5,
        });

        Assert.EndsWith("say-hello.grpc.yaml", created.FilePath);
        string first = File.ReadAllText(created.FilePath);
        Assert.Contains("source: reflection", first);
        Assert.DoesNotContain("protoFiles", first);

        GrpcRequestItem back = Assert.IsType<GrpcRequestItem>(store.Load().EnumerateRequests().Single().Request);
        Assert.True(back.IgnoreCertificateErrors);
        Assert.Equal(5, back.DeadlineSeconds);
        Assert.False(store.SaveRequest(new WorkspaceRequest { FilePath = created.FilePath, Request = back, Parent = ws.Requests }));
        Assert.Equal(first, File.ReadAllText(created.FilePath));
    }

    [Fact]
    public void Mcp_Http_OnlyWritesHttpKeys()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        Workspace ws = store.Load();
        WorkspaceRequest created = store.CreateRequest(ws.Requests, new McpRequestItem
        {
            Name = "Remote",
            Transport = McpTransportType.Http,
            Command = "ignored",
            Url = "http://localhost:3001/mcp",
            Headers = { ["Authorization"] = "Bearer x" },
            Operation = McpOperation.ListTools,
            ArgumentsJson = "{\"a\":1}",
        });

        string text = File.ReadAllText(created.FilePath);
        Assert.EndsWith("remote.mcp.yaml", created.FilePath);
        Assert.DoesNotContain("command", text);
        Assert.DoesNotContain("arguments", text);
        Assert.Contains("url: http://localhost:3001/mcp", text);
        McpRequestItem back = Assert.IsType<McpRequestItem>(store.Load().EnumerateRequests().Single().Request);
        Assert.Equal(McpTransportType.Http, back.Transport);
        Assert.Equal("Bearer x", back.Headers["Authorization"]);
    }

    [Fact]
    public void GrpcAndMcpFolders_DoNotInheritHeadersOrAuthFromRequestsRoot()
    {
        using TempDirectory dir = new();
        dir.Write("workspace.yaml", "name: W\n");
        dir.Write("requests/_folder.yaml", "headers:\n  X-Api-Key: root-secret\nauth:\n  type: bearer\n  token: root-token\n");
        dir.Write("requests/a.req.yaml", "kind: http\nname: A\nurl: http://x\n");
        dir.Write("grpc/g.grpc.yaml", "kind: grpc\nname: G\nurl: http://x\n");
        dir.Write("mcp/m.mcp.yaml", "kind: mcp\nname: M\ntransport: http\nurl: http://x\n");
        Workspace ws = new WorkspaceStore(dir.Path).Load();
        Core.Variables.RequestContextBuilder builder = new(ws);

        WorkspaceRequest http = ws.Requests.Requests.Single();
        Assert.Equal("root-secret", ((HttpRequestItem)builder.Build(http.Request, http.Parent, null).Request).Headers["X-Api-Key"]);
        WorkspaceRequest grpc = ws.Requests.Folders.Single(f => f.DisplayName == "grpc").Requests.Single();
        Assert.False(((GrpcRequestItem)builder.Build(grpc.Request, grpc.Parent, null).Request).Metadata.ContainsKey("X-Api-Key"));
        WorkspaceRequest mcp = ws.Requests.Folders.Single(f => f.DisplayName == "mcp").Requests.Single();
        Assert.Empty(((McpRequestItem)builder.Build(mcp.Request, mcp.Parent, null).Request).Headers);
    }
}
