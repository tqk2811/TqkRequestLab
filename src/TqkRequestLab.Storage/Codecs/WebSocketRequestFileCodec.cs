using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage.Files;
using TqkRequestLab.Storage.Helpers;
using TqkRequestLab.Storage.Interfaces;

namespace TqkRequestLab.Storage.Codecs;

/// <summary>Codec cho request <c>kind: websocket</c> (file <c>*.ws.yaml</c>).</summary>
public class WebSocketRequestFileCodec : IRequestFileCodec
{
    private readonly YamlFileAccess _yaml;

    public WebSocketRequestFileCodec(YamlFileAccess yaml)
    {
        _yaml = yaml;
    }

    public string Kind => WebSocketRequestItem.KindName;

    public string FileSuffix => WorkspaceLayout.WebSocketFileSuffix;

    public RequestItem Read(string path)
    {
        WebSocketRequestFile file = _yaml.Read<WebSocketRequestFile>(path) ?? new WebSocketRequestFile();
        return new WebSocketRequestItem
        {
            Name = string.IsNullOrWhiteSpace(file.Name) ? Path.GetFileName(path) : file.Name,
            Order = file.Order,
            Url = file.Url ?? string.Empty,
            Subprotocols = file.Subprotocols ?? new(),
            Headers = FileModelMapper.ToModel(file.Headers),
            Auth = FileModelMapper.ToModel(file.Auth),
            MessageType = FileModelMapper.EnumToModel(file.MessageType, WebSocketPayloadType.Text),
            Message = file.Message ?? string.Empty,
            Variables = FileModelMapper.ToModel(file.Variables),
            Scripts = FileModelMapper.ToModel(file.Scripts),
        };
    }

    public bool Write(string path, RequestItem request)
    {
        if (request is not WebSocketRequestItem ws)
            throw new ArgumentException($"Expected {nameof(WebSocketRequestItem)}, got {request.GetType().Name}.", nameof(request));

        WebSocketRequestFile file = new()
        {
            Kind = Kind,
            Name = ws.Name,
            Order = ws.Order,
            Url = ws.Url,
            Subprotocols = ws.Subprotocols.Count > 0 ? new(ws.Subprotocols) : null,
            Headers = FileModelMapper.ToFile(ws.Headers),
            Auth = FileModelMapper.ToFile(ws.Auth),
            MessageType = ws.MessageType == WebSocketPayloadType.Text ? null : FileModelMapper.EnumToFile(ws.MessageType),
            Message = string.IsNullOrEmpty(ws.Message) ? null : GrpcRequestFileCodec.EnsureTrailingNewLine(ws.Message),
            Variables = FileModelMapper.ToFile(ws.Variables),
            Scripts = FileModelMapper.ToFile(ws.Scripts),
        };
        return _yaml.Write(path, file);
    }
}
