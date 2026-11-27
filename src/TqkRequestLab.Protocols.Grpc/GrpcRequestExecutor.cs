using System.Diagnostics;
using System.Text.Json;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Protocols.Grpc.Codec;
using TqkRequestLab.Protocols.Grpc.Models;

namespace TqkRequestLab.Protocols.Grpc;

/// <summary>
/// Gọi gRPC động: nạp descriptor (file <c>.proto</c> hoặc Server Reflection), mã hoá body JSON theo descriptor,
/// gọi qua <see cref="CallInvoker"/> với marshaller <c>byte[]</c>, giải mã response ra JSON.
/// Hỗ trợ unary và cả ba kiểu stream. Mỗi lần gọi tạo và dispose một <see cref="GrpcChannel"/> riêng.
/// <para>
/// Lỗi gRPC (<see cref="RpcException"/>) trả về như một kết quả có mã trạng thái gRPC trong <see cref="RequestResult.StatusCode"/>;
/// <see cref="RequestResult.Error"/> chỉ dùng cho lỗi trước khi gọi được (URL sai, descriptor lỗi, body không khớp message).
/// </para>
/// </summary>
public sealed class GrpcRequestExecutor : IRequestExecutor
{
    private static readonly Marshaller<byte[]> _bytes = Marshallers.Create(x => x, x => x);

    private readonly HttpMessageHandler? _handler;
    private readonly JsonToProtobufWriter _writer = new();
    private readonly ProtobufToJsonReader _reader = new();

    public GrpcRequestExecutor()
    {
    }

    /// <param name="handler">Handler dùng chung (vd TestServer); executor KHÔNG dispose nó. null thì mỗi lần gọi tự tạo handler.</param>
    public GrpcRequestExecutor(HttpMessageHandler? handler)
    {
        _handler = handler;
    }

    public string Kind => GrpcRequestItem.KindName;

    /// <summary>Nạp danh sách service/method theo cấu hình của request (đã gộp kế thừa, chưa thay biến).</summary>
    /// <exception cref="GrpcSchemaException">Không nạp được.</exception>
    /// <exception cref="RpcException">Server reflection lỗi.</exception>
    public async Task<GrpcSchema> LoadSchemaAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
    {
        GrpcRequestItem request = Resolve(context);
        Metadata metadata;
        try { metadata = BuildMetadata(request.Metadata); }
        catch (FormatException ex) { throw new GrpcSchemaException(ex.Message, ex); }
        using GrpcChannel channel = CreateChannel(request);
        return await LoadSchemaAsync(request, context.WorkspaceRoot, channel, metadata, cancellationToken);
    }

    public async Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (context.Request is not GrpcRequestItem)
            throw new ArgumentException($"Expected {nameof(GrpcRequestItem)}.", nameof(context));

        Stopwatch sw = Stopwatch.StartNew();
        List<StreamMessage> log = new();
        void Log(StreamDirection direction, string content)
        {
            StreamMessage m = new(sw.Elapsed, direction, content);
            lock (log) log.Add(m);
            context.OnMessage?.Invoke(m);
        }

        GrpcRequestItem request;
        GrpcChannel channel;
        Metadata metadata;
        try
        {
            request = Resolve(context);
            metadata = BuildMetadata(request.Metadata);
            channel = CreateChannel(request);
        }
        catch (Exception ex) when (ex is UriFormatException or ArgumentException or InvalidOperationException or FormatException)
        {
            return new RequestResult { Error = "Invalid request: " + ex.Message };
        }

        string requestLine = $"{request.Url} /{request.Service}/{request.Method}";
        using (channel)
        {
            GrpcMethodInfo? method;
            List<byte[]> messages;
            try
            {
                GrpcSchema schema = await LoadSchemaAsync(request, context.WorkspaceRoot, channel, metadata, cancellationToken);
                method = schema.FindMethod(request.Service, request.Method);
                if (method is null)
                    return new RequestResult { Error = $"Method '{request.Service}/{request.Method}' not found.", SentRequestLine = requestLine, Elapsed = sw.Elapsed };
                messages = EncodeBody(method, request.Body);
            }
            catch (GrpcSchemaException ex)
            {
                return new RequestResult { Error = ex.Message, SentRequestLine = requestLine, Elapsed = sw.Elapsed };
            }
            catch (RpcException ex)
            {
                return new RequestResult { Error = $"Server reflection failed: {ex.Status.StatusCode} {ex.Status.Detail}", SentRequestLine = requestLine, Elapsed = sw.Elapsed };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new RequestResult { Error = "Cancelled.", SentRequestLine = requestLine, Elapsed = sw.Elapsed };
            }
            catch (HttpRequestException ex)
            {
                return new RequestResult { Error = ex.Message, SentRequestLine = requestLine, Elapsed = sw.Elapsed };
            }

            Method<byte[], byte[]> grpcMethod = new(method.MethodType, request.Service, request.Method, _bytes, _bytes);
            CallOptions options = new(
                headers: metadata,
                deadline: request.DeadlineSeconds is > 0 ? DateTime.UtcNow.AddSeconds(request.DeadlineSeconds.Value) : null,
                cancellationToken: cancellationToken);

            CallInvoker invoker = channel.CreateCallInvoker();
            List<string> responses = new();
            Metadata? responseHeaders = null;
            Func<Metadata>? trailers = null;
            TimeSpan toHeaders = TimeSpan.Zero;
            try
            {
                switch (method.MethodType)
                {
                    case MethodType.Unary:
                    {
                        Log(StreamDirection.Sent, _reader.ToJsonOrMarker(method.InputType, messages[0]));
                        using AsyncUnaryCall<byte[]> call = invoker.AsyncUnaryCall(grpcMethod, null, options, messages[0]);
                        trailers = call.GetTrailers;
                        responseHeaders = await call.ResponseHeadersAsync;
                        toHeaders = sw.Elapsed;
                        responses.Add(_reader.ToJsonOrMarker(method.OutputType, await call.ResponseAsync));
                        Log(StreamDirection.Received, responses[^1]);
                        break;
                    }
                    case MethodType.ServerStreaming:
                    {
                        Log(StreamDirection.Sent, _reader.ToJsonOrMarker(method.InputType, messages[0]));
                        using AsyncServerStreamingCall<byte[]> call = invoker.AsyncServerStreamingCall(grpcMethod, null, options, messages[0]);
                        trailers = call.GetTrailers;
                        responseHeaders = await call.ResponseHeadersAsync;
                        toHeaders = sw.Elapsed;
                        await ReadAllAsync(call.ResponseStream, method, responses, Log, cancellationToken);
                        break;
                    }
                    case MethodType.ClientStreaming:
                    {
                        using AsyncClientStreamingCall<byte[], byte[]> call = invoker.AsyncClientStreamingCall(grpcMethod, null, options);
                        trailers = call.GetTrailers;
                        await WriteAllAsync(call.RequestStream, method, messages, Log);
                        responseHeaders = await call.ResponseHeadersAsync;
                        toHeaders = sw.Elapsed;
                        responses.Add(_reader.ToJsonOrMarker(method.OutputType, await call.ResponseAsync));
                        Log(StreamDirection.Received, responses[^1]);
                        break;
                    }
                    default:
                    {
                        using AsyncDuplexStreamingCall<byte[], byte[]> call = invoker.AsyncDuplexStreamingCall(grpcMethod, null, options);
                        trailers = call.GetTrailers;
                        Task reading = ReadAllAsync(call.ResponseStream, method, responses, Log, cancellationToken);
                        await WriteAllAsync(call.RequestStream, method, messages, Log);
                        responseHeaders = await call.ResponseHeadersAsync;
                        toHeaders = sw.Elapsed;
                        await reading;
                        break;
                    }
                }
                sw.Stop();
                return new RequestResult
                {
                    StatusCode = (int)StatusCode.OK,
                    StatusLabel = StatusCode.OK.ToString(),
                    IsSuccess = true,
                    Headers = ToHeaders(responseHeaders),
                    Trailers = ToHeaders(trailers?.Invoke()),
                    Body = System.Text.Encoding.UTF8.GetBytes(JoinResponses(method, responses)),
                    ContentType = "application/json",
                    TimeToHeaders = toHeaders,
                    Elapsed = sw.Elapsed,
                    SentRequestLine = requestLine,
                    Messages = Snapshot(log),
                };
            }
            catch (RpcException ex) when (!(ex.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested))
            {
                sw.Stop();
                Log(StreamDirection.Info, $"{ex.StatusCode}: {ex.Status.Detail}");
                return new RequestResult
                {
                    StatusCode = (int)ex.StatusCode,
                    StatusLabel = ex.StatusCode.ToString(),
                    ReasonPhrase = ex.Status.Detail,
                    IsSuccess = false,
                    Headers = ToHeaders(responseHeaders),
                    Trailers = ToHeaders(ex.Trailers),
                    Body = System.Text.Encoding.UTF8.GetBytes(responses.Count == 0 ? ex.Status.Detail : JoinResponses(method, responses)),
                    ContentType = responses.Count == 0 ? "text/plain" : "application/json",
                    TimeToHeaders = toHeaders,
                    Elapsed = sw.Elapsed,
                    SentRequestLine = requestLine,
                    Messages = Snapshot(log),
                };
            }
            catch (Exception ex) when (ex is OperationCanceledException or RpcException && cancellationToken.IsCancellationRequested)
            {
                return new RequestResult { Error = "Cancelled.", Elapsed = sw.Elapsed, SentRequestLine = requestLine, Messages = Snapshot(log) };
            }
            catch (GrpcSchemaException ex)
            {
                return new RequestResult { Error = ex.Message, Elapsed = sw.Elapsed, SentRequestLine = requestLine, Messages = Snapshot(log) };
            }
            catch (Exception ex) when (ex is InvalidProtocolBufferException or InvalidOperationException or FormatException or IOException)
            {
                // Lỗi ngoài dự kiến giữa chừng (vd stream hỏng): vẫn trả các tin đã nhận để người dùng xem.
                Log(StreamDirection.Info, "Error: " + ex.Message);
                return new RequestResult { Error = ex.Message, Elapsed = sw.Elapsed, SentRequestLine = requestLine, Messages = Snapshot(log) };
            }
        }
    }

    private static List<StreamMessage> Snapshot(List<StreamMessage> log)
    {
        lock (log) return new List<StreamMessage>(log);
    }

    private static string JoinResponses(GrpcMethodInfo method, List<string> responses)
    {
        if (method.MethodType is MethodType.Unary or MethodType.ClientStreaming) return responses.Count > 0 ? responses[0] : string.Empty;
        return "[\n" + string.Join(",\n", responses) + "\n]";
    }

    private async Task ReadAllAsync(IAsyncStreamReader<byte[]> stream, GrpcMethodInfo method, List<string> responses,
        Action<StreamDirection, string> log, CancellationToken cancellationToken)
    {
        while (await stream.MoveNext(cancellationToken))
        {
            string json = _reader.ToJsonOrMarker(method.OutputType, stream.Current);
            lock (responses) responses.Add(json);
            log(StreamDirection.Received, json);
        }
    }

    private async Task WriteAllAsync(IClientStreamWriter<byte[]> stream, GrpcMethodInfo method, List<byte[]> messages, Action<StreamDirection, string> log)
    {
        foreach (byte[] m in messages)
        {
            log(StreamDirection.Sent, _reader.ToJsonOrMarker(method.InputType, m));
            await stream.WriteAsync(m);
        }
        await stream.CompleteAsync();
    }

    /// <summary>Client streaming nhận mảng JSON (mỗi phần tử một message) hoặc một object; unary/server streaming chỉ nhận object.</summary>
    private List<byte[]> EncodeBody(GrpcMethodInfo method, string body)
    {
        string text = string.IsNullOrWhiteSpace(body) ? "{}" : body;
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            throw new GrpcSchemaException("Invalid JSON body: " + ex.Message, ex);
        }
        using (doc)
        {
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                if (!method.IsClientStreaming)
                    throw new GrpcSchemaException("A JSON array body is only allowed for client/bidi streaming methods.");
                return doc.RootElement.EnumerateArray().Select(e => _writer.Write(method.InputType, e)).ToList();
            }
            return [_writer.Write(method.InputType, doc.RootElement)];
        }
    }

    private static async Task<GrpcSchema> LoadSchemaAsync(GrpcRequestItem request, string? workspaceRoot, GrpcChannel channel, Metadata metadata,
        CancellationToken cancellationToken)
    {
        if (request.Source == GrpcDescriptorSource.ProtoFiles)
        {
            string root = Path.Combine(workspaceRoot ?? Environment.CurrentDirectory, GrpcRequestItem.ProtosDirectory);
            return new ProtoFileLoader(root).Load(request.ProtoFiles);
        }
        return await new ReflectionDescriptorLoader(channel.CreateCallInvoker()).LoadAsync(metadata, cancellationToken);
    }

    /// <summary>Bản sao đã thay biến ở URL, metadata, body.</summary>
    private static GrpcRequestItem Resolve(RequestExecutionContext context)
    {
        GrpcRequestItem source = (GrpcRequestItem)context.Request;
        GrpcRequestItem r = (GrpcRequestItem)source.Clone();
        IVariableResolver v = context.Variables;
        r.Url = v.Resolve(source.Url).Trim();
        r.Service = v.Resolve(source.Service).Trim();
        r.Method = v.Resolve(source.Method).Trim();
        r.Body = v.Resolve(source.Body);
        r.Metadata = source.Metadata.ToDictionary(x => v.Resolve(x.Key).Trim(), x => v.Resolve(x.Value));
        r.ProtoFiles = source.ProtoFiles.Select(x => v.Resolve(x)).ToList();
        return r;
    }

    private GrpcChannel CreateChannel(GrpcRequestItem request)
    {
        if (string.IsNullOrEmpty(request.Url)) throw new ArgumentException("Server URL is empty.");
        string url = request.Url.Contains("://", StringComparison.Ordinal) ? request.Url : "http://" + request.Url;
        Uri uri = new(url);
        if (uri.Scheme is not ("http" or "https")) throw new ArgumentException($"Unsupported scheme '{uri.Scheme}' (use http:// for plaintext or https:// for TLS).");

        GrpcChannelOptions options = new() { MaxReceiveMessageSize = 64 * 1024 * 1024 };
        if (_handler is not null)
        {
            options.HttpHandler = _handler;
            options.DisposeHttpClient = false;
        }
        else
        {
            SocketsHttpHandler handler = new() { EnableMultipleHttp2Connections = true };
            if (request.IgnoreCertificateErrors)
                handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
            options.HttpHandler = handler;
            options.DisposeHttpClient = true;
        }
        return GrpcChannel.ForAddress(uri, options);
    }

    private static Metadata BuildMetadata(Dictionary<string, string> values)
    {
        Metadata metadata = new();
        foreach ((string key, string value) in values)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            string k = key.Trim().ToLowerInvariant();
            if (k.EndsWith(Metadata.BinaryHeaderSuffix, StringComparison.Ordinal))
            {
                byte[] bytes;
                try { bytes = Convert.FromBase64String(value.Trim()); }
                catch (FormatException) { throw new FormatException($"Metadata '{k}' must be base64."); }
                metadata.Add(k, bytes);
            }
            else
                metadata.Add(k, value);
        }
        return metadata;
    }

    private static List<ResponseHeader> ToHeaders(Metadata? metadata)
    {
        List<ResponseHeader> list = new();
        if (metadata is null) return list;
        foreach (Metadata.Entry e in metadata)
            list.Add(new ResponseHeader(e.Key, e.IsBinary ? Convert.ToBase64String(e.ValueBytes) : e.Value));
        return list;
    }
}
