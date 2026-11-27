using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage.Files;
using TqkRequestLab.Storage.Helpers;
using TqkRequestLab.Storage.Interfaces;

namespace TqkRequestLab.Storage.Codecs;

/// <summary>Codec cho request <c>kind: http</c>.</summary>
public class HttpRequestFileCodec : IRequestFileCodec
{
    private readonly YamlFileAccess _yaml;

    public HttpRequestFileCodec(YamlFileAccess yaml)
    {
        _yaml = yaml;
    }

    public string Kind => HttpRequestItem.KindName;

    public string FileSuffix => WorkspaceLayout.RequestFileSuffix;

    public RequestItem Read(string path)
    {
        HttpRequestFile file = _yaml.Read<HttpRequestFile>(path) ?? new HttpRequestFile();
        return new HttpRequestItem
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
        if (request is not HttpRequestItem http)
            throw new ArgumentException($"Expected {nameof(HttpRequestItem)}, got {request.GetType().Name}.", nameof(request));

        HttpRequestFile file = new()
        {
            Kind = Kind,
            Name = http.Name,
            Order = http.Order,
            Method = http.Method,
            Url = http.Url,
            Headers = FileModelMapper.ToFile(http.Headers),
            Body = http.Body.Type == BodyType.None && string.IsNullOrEmpty(http.Body.Content)
                ? null
                : new BodyFile { Type = FileModelMapper.EnumToFile(http.Body.Type), Content = http.Body.Content },
            Auth = FileModelMapper.ToFile(http.Auth),
            Variables = FileModelMapper.ToFile(http.Variables),
            Scripts = FileModelMapper.ToFile(http.Scripts),
        };
        return _yaml.Write(path, file);
    }
}
