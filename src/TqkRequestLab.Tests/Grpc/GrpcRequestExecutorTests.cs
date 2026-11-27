using System.Text;
using System.Text.Json;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Protocols.Grpc;
using TqkRequestLab.Protocols.Grpc.Codec;
using TqkRequestLab.Protocols.Grpc.Models;
using TqkRequestLab.Tests.Grpc.Generated;

namespace TqkRequestLab.Tests.Grpc;

public class GrpcRequestExecutorTests
{
    private static GrpcRequestItem Request(string address, string method, string body) => new()
    {
        Name = "t",
        Url = "{{host}}",
        Service = "trl.test.Tester",
        Method = method,
        Body = body,
        Metadata = new() { ["x-test"] = "{{token}}" },
    };

    private static RequestExecutionContext Context(RequestItem request, string address, string? root = null, Action<StreamMessage>? onMessage = null)
        => new(request, new VariableResolver([new Dictionary<string, string> { ["host"] = address, ["token"] = "abc" }]))
        {
            WorkspaceRoot = root,
            OnMessage = onMessage,
        };

    private static JsonElement Json(RequestResult result) => JsonDocument.Parse(Encoding.UTF8.GetString(result.Body)).RootElement;

    [Fact]
    public async Task Unary_ViaReflection_RoundTripsJsonAndMetadata()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync();
        GrpcRequestItem req = Request(server.Address, "Echo", """
            {"message":"xin chào","big":"9007199254740993","mood":"HAPPY","values":[1,2,3],"tags":{"a":"b"},
             "inner":{"flag":true},"at":"2026-01-02T03:04:05Z","data":"AQID","ratio":1.5,"user_name":"snake"}
            """);

        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(Context(req, server.Address));

        Assert.Null(result.Error);
        Assert.True(result.IsSuccess);
        Assert.Equal("OK", result.StatusLabel);
        JsonElement echo = Json(result).GetProperty("echo");
        Assert.Equal("xin chào", echo.GetProperty("message").GetString());
        Assert.Equal("9007199254740993", echo.GetProperty("big").GetString());
        Assert.Equal("HAPPY", echo.GetProperty("mood").GetString());
        Assert.Equal(3, echo.GetProperty("values").GetArrayLength());
        Assert.Equal("b", echo.GetProperty("tags").GetProperty("a").GetString());
        Assert.True(echo.GetProperty("inner").GetProperty("flag").GetBoolean());
        Assert.Equal("2026-01-02T03:04:05Z", echo.GetProperty("at").GetString());
        Assert.Equal("AQID", echo.GetProperty("data").GetString());
        Assert.Equal(1.5, echo.GetProperty("ratio").GetDouble());
        Assert.Equal("snake", echo.GetProperty("userName").GetString());
        Assert.Equal("abc", Json(result).GetProperty("metadata").GetString());
        Assert.Equal(2, result.Messages.Count);
    }

    [Fact]
    public async Task Unary_ViaProtoFiles_Works()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync(reflection: false);
        using TempDirectory ws = new();
        ws.Write(Path.Combine(GrpcRequestItem.ProtosDirectory, "tester.proto"),
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "GrpcProtos", "tester.proto")));
        GrpcRequestItem req = Request(server.Address, "Echo", "{\"message\":\"hi\"}");
        req.Source = GrpcDescriptorSource.ProtoFiles;
        req.ProtoFiles = ["tester.proto"];

        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(Context(req, server.Address, ws.Path));

        Assert.Null(result.Error);
        Assert.Equal("hi", Json(result).GetProperty("echo").GetProperty("message").GetString());
    }

    [Fact]
    public async Task ServerStreaming_CollectsAllMessages_AndReportsLive()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync();
        List<StreamMessage> live = new();
        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(
            Context(Request(server.Address, "Count", "{\"count\":3}"), server.Address, onMessage: m => { lock (live) live.Add(m); }));

        Assert.Null(result.Error);
        JsonElement arr = Json(result);
        Assert.Equal(3, arr.GetArrayLength());
        Assert.Equal("#3", arr[2].GetProperty("echo").GetProperty("message").GetString());
        Assert.Equal(3, live.Count(m => m.Direction == StreamDirection.Received));
    }

    [Fact]
    public async Task ClientStreaming_SendsEachArrayElement()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync();
        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(
            Context(Request(server.Address, "Sum", "[{\"value\":1},{\"value\":\"2\"},{\"value\":39}]"), server.Address));

        Assert.Null(result.Error);
        Assert.Equal("42", Json(result).GetProperty("value").GetString());
        Assert.Equal(3, result.Messages.Count(m => m.Direction == StreamDirection.Sent));
    }

    [Fact]
    public async Task Bidi_EchoesEveryMessage()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync();
        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(
            Context(Request(server.Address, "Chat", "[{\"message\":\"a\"},{\"message\":\"b\"}]"), server.Address));

        Assert.Null(result.Error);
        JsonElement arr = Json(result);
        Assert.Equal(2, arr.GetArrayLength());
        Assert.Equal("re: b", arr[1].GetProperty("echo").GetProperty("message").GetString());
    }

    [Fact]
    public async Task RpcError_IsReturnedAsStatus_WithTrailers()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync();
        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(Context(Request(server.Address, "Fail", "{}"), server.Address));

        Assert.Null(result.Error);
        Assert.False(result.IsSuccess);
        Assert.Equal(5, result.StatusCode);
        Assert.Equal("NotFound", result.StatusLabel);
        Assert.Equal("nothing here", result.ReasonPhrase);
        Assert.Contains(result.Trailers, t => t.Name == "x-reason" && t.Value == "test");
    }

    [Fact]
    public async Task UnknownField_IsReportedBeforeCalling()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync();
        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(Context(Request(server.Address, "Echo", "{\"nope\":1}"), server.Address));

        Assert.NotNull(result.Error);
        Assert.Contains("nope", result.Error);
    }

    [Fact]
    public async Task ArrayBody_ForUnary_IsRejected()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync();
        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(Context(Request(server.Address, "Echo", "[{}]"), server.Address));

        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task LoadSchema_ListsServicesAndMethodTypes()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync();
        GrpcSchema schema = await new GrpcRequestExecutor().LoadSchemaAsync(Context(Request(server.Address, "Echo", "{}"), server.Address));

        GrpcServiceInfo service = Assert.Single(schema.Services);
        Assert.Equal("trl.test.Tester", service.FullName);
        Assert.Equal(global::Grpc.Core.MethodType.DuplexStreaming, schema.FindMethod("trl.test.Tester", "Chat")!.MethodType);
        Assert.Equal(global::Grpc.Core.MethodType.ClientStreaming, schema.FindMethod("trl.test.Tester", "Sum")!.MethodType);
    }

    [Fact]
    public async Task UnreachableServer_ReturnsUnavailable()
    {
        GrpcRequestItem req = Request("", "Echo", "{}");
        req.Source = GrpcDescriptorSource.ProtoFiles;
        req.ProtoFiles = ["tester.proto"];
        using TempDirectory ws = new();
        ws.Write(Path.Combine(GrpcRequestItem.ProtosDirectory, "tester.proto"),
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "GrpcProtos", "tester.proto")));

        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(Context(req, "http://127.0.0.1:1", ws.Path));

        Assert.False(result.IsSuccess);
        Assert.Equal("Unavailable", result.StatusLabel);
    }

    [Fact]
    public void Codec_RoundTripsAgainstGeneratedTypes()
    {
        EchoRequest original = new()
        {
            Message = "m",
            Big = -5,
            Mood = Mood.Sad,
            Values = { 7, 8 },
            Tags = { ["k"] = "v" },
            Inner = new Inner { Flag = true },
            Ratio = double.NaN,
        };
        string json = new ProtobufToJsonReader().ToJson(EchoRequest.Descriptor, Google.Protobuf.MessageExtensions.ToByteArray(original));
        byte[] back = new JsonToProtobufWriter().Write(EchoRequest.Descriptor, json);

        Assert.Equal(original, EchoRequest.Parser.ParseFrom(back));
    }

    [Fact]
    public void Template_ContainsEveryField()
    {
        string template = new MessageTemplateBuilder().Build(EchoRequest.Descriptor);
        using JsonDocument doc = JsonDocument.Parse(template);
        foreach (string name in new[] { "message", "big", "mood", "values", "tags", "inner", "at", "data", "ratio", "userName" })
            Assert.True(doc.RootElement.TryGetProperty(name, out _), name);
        // Template phải mã hoá lại được.
        new JsonToProtobufWriter().Write(EchoRequest.Descriptor, template);
    }

    [Fact]
    public async Task InvalidBinaryMetadata_IsReportedAsError_NotThrown()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync();
        GrpcRequestItem req = Request(server.Address, "Echo", "{}");
        req.Metadata["x-sig-bin"] = "not base64!";

        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(Context(req, server.Address));

        Assert.NotNull(result.Error);
        Assert.Contains("x-sig-bin", result.Error);
    }

    [Fact]
    public async Task UndecodableResponse_IsMarked_InsteadOfFailingTheCall()
    {
        await using GrpcTestServer server = await GrpcTestServer.StartAsync(reflection: false);
        using TempDirectory ws = new();
        // Khai báo sai kiểu field 1 của EchoReply (server gửi message lồng, client tưởng là fixed64) để response không giải mã được.
        string proto = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "GrpcProtos", "tester.proto"))
            .Replace("message EchoReply {\n  EchoRequest echo = 1;", "message EchoReply {\n  fixed64 echo = 1;")
            .Replace("message EchoReply {\r\n  EchoRequest echo = 1;", "message EchoReply {\r\n  fixed64 echo = 1;");
        Assert.Contains("fixed64 echo = 1;", proto);
        ws.Write(Path.Combine(GrpcRequestItem.ProtosDirectory, "tester.proto"), proto);
        GrpcRequestItem req = Request(server.Address, "Count", "{\"count\":2}");
        req.Source = GrpcDescriptorSource.ProtoFiles;
        req.ProtoFiles = ["tester.proto"];

        RequestResult result = await new GrpcRequestExecutor().ExecuteAsync(Context(req, server.Address, ws.Path));

        Assert.Null(result.Error);
        Assert.Equal(2, result.Messages.Count(m => m.Direction == StreamDirection.Received));
        Assert.All(result.Messages.Where(m => m.Direction == StreamDirection.Received), m => Assert.Contains("$decodeError", m.Content));
    }

    [Fact]
    public void Codec_InvalidBoolMapKey_IsSchemaError()
    {
        using TempDirectory dir = new();
        dir.Write("m.proto", "syntax = \"proto3\";\npackage t;\nmessage M { map<bool, string> flags = 1; }\nservice S { rpc Do (M) returns (M); }\n");
        Google.Protobuf.Reflection.MessageDescriptor m = new ProtoFileLoader(dir.Path).Load(["m.proto"]).FindMethod("t.S", "Do")!.InputType;
        JsonToProtobufWriter writer = new();

        Assert.NotEmpty(writer.Write(m, "{\"flags\":{\"true\":\"y\"}}"));
        GrpcSchemaException ex = Assert.Throws<GrpcSchemaException>(() => writer.Write(m, "{\"flags\":{\"maybe\":\"y\"}}"));
        Assert.Contains("maybe", ex.Message);
    }

    [Theory]
    [InlineData("{\"big\": 1.5}")]
    [InlineData("{\"big\": 1e30}")]
    [InlineData("{\"values\": [2.5]}")]
    public void Codec_FractionalOrOutOfRangeInteger_IsRejected(string json)
    {
        Assert.Throws<GrpcSchemaException>(() => new JsonToProtobufWriter().Write(EchoRequest.Descriptor, json));
    }

    [Fact]
    public void Codec_IntegerWrittenAsWholeDouble_IsAccepted()
    {
        byte[] bytes = new JsonToProtobufWriter().Write(EchoRequest.Descriptor, "{\"big\": 3.0, \"values\": [1e2]}");
        EchoRequest back = EchoRequest.Parser.ParseFrom(bytes);
        Assert.Equal(3, back.Big);
        Assert.Equal([100], back.Values);
    }

    [Fact]
    public void ProtoFileLoader_RejectsRelativePathOutsideImportPath()
    {
        using TempDirectory dir = new();
        const string proto = "syntax = \"proto3\";\npackage t;\nmessage M { string a = 1; }\nservice S { rpc Do (M) returns (M); }\n";
        dir.Write("protos/in.proto", proto);
        dir.Write("outside.proto", proto);
        ProtoFileLoader loader = new(dir.Combine("protos"));

        Assert.NotNull(loader.Load(["in.proto"]).FindMethod("t.S", "Do"));
        foreach (string bad in new[] { "../outside.proto", "sub/../../outside.proto", "..\\outside.proto" })
        {
            GrpcSchemaException ex = Assert.Throws<GrpcSchemaException>(() => loader.Load([bad]));
            Assert.Contains("outside", ex.Message);
        }
    }

    [Theory]
    [InlineData("../secret.proto")]
    [InlineData("sub/../../secret.proto")]
    public void ProtoFileLoader_RejectsImportOutsideImportPath(string import)
    {
        using TempDirectory dir = new();
        dir.Write("secret.proto", "syntax = \"proto3\";\npackage s;\nmessage Secret { string a = 1; }\n");
        dir.Write("protos/in.proto", $"syntax = \"proto3\";\npackage t;\nimport \"{import}\";\nservice S {{ rpc Do (s.Secret) returns (s.Secret); }}\n");
        ProtoFileLoader loader = new(dir.Combine("protos"));

        GrpcSchemaException ex = Assert.Throws<GrpcSchemaException>(() => loader.Load(["in.proto"]));
        Assert.Contains("outside", ex.Message);
    }
}
