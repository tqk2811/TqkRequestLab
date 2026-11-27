using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage.Files;
using TqkRequestLab.Storage.Helpers;
using TqkRequestLab.Storage.Interfaces;

namespace TqkRequestLab.Storage.Codecs;

/// <summary>Codec cho request <c>kind: sse</c> (file <c>*.sse.yaml</c>).</summary>
public class SseRequestFileCodec : IRequestFileCodec
{
    private readonly YamlFileAccess _yaml;

    public SseRequestFileCodec(YamlFileAccess yaml)
    {
        _yaml = yaml;
    }

    public string Kind => SseRequestItem.KindName;

    public string FileSuffix => WorkspaceLayout.SseFileSuffix;

    public RequestItem Read(string path)
    {
        SseRequestFile file = _yaml.Read<SseRequestFile>(path) ?? new SseRequestFile();
        return new SseRequestItem
        {
            Name = string.IsNullOrWhiteSpace(file.Name) ? Path.GetFileName(path) : file.Name,
            Order = file.Order,
            Method = string.IsNullOrWhiteSpace(file.Method) ? "GET" : file.Method.Trim().ToUpperInvariant(),
            Url = file.Url ?? string.Empty,
            Headers = FileModelMapper.ToModel(file.Headers),
            Body = new RequestBody
            {
                Type = FileModelMapper.EnumToModel(file.Body?.Type, BodyType.None),
                Content = file.Body?.Content,
            },
            Auth = FileModelMapper.ToModel(file.Auth),
            Variables = FileModelMapper.ToModel(file.Variables),
            Scripts = FileModelMapper.ToModel(file.Scripts),
        };
    }

    public bool Write(string path, RequestItem request)
    {
        if (request is not SseRequestItem sse)
            throw new ArgumentException($"Expected {nameof(SseRequestItem)}, got {request.GetType().Name}.", nameof(request));

        SseRequestFile file = new()
        {
            Kind = Kind,
            Name = sse.Name,
            Order = sse.Order,
            Method = sse.Method,
            Url = sse.Url,
            Headers = FileModelMapper.ToFile(sse.Headers),
            Body = sse.Body.Type == BodyType.None && string.IsNullOrEmpty(sse.Body.Content)
                ? null
                : new BodyFile { Type = FileModelMapper.EnumToFile(sse.Body.Type), Content = sse.Body.Content },
            Auth = FileModelMapper.ToFile(sse.Auth),
            Variables = FileModelMapper.ToFile(sse.Variables),
            Scripts = FileModelMapper.ToFile(sse.Scripts),
        };
        return _yaml.Write(path, file);
    }
}
