using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage.Files;
using TqkRequestLab.Storage.Helpers;
using TqkRequestLab.Storage.Interfaces;

namespace TqkRequestLab.Storage.Codecs;

/// <summary>Codec cho request <c>kind: graphql</c> (file <c>*.gql.yaml</c>).</summary>
public class GraphQlRequestFileCodec : IRequestFileCodec
{
    private readonly YamlFileAccess _yaml;

    public GraphQlRequestFileCodec(YamlFileAccess yaml)
    {
        _yaml = yaml;
    }

    public string Kind => GraphQlRequestItem.KindName;

    public string FileSuffix => WorkspaceLayout.GraphQlFileSuffix;

    public RequestItem Read(string path)
    {
        GraphQlRequestFile file = _yaml.Read<GraphQlRequestFile>(path) ?? new GraphQlRequestFile();
        return new GraphQlRequestItem
        {
            Name = string.IsNullOrWhiteSpace(file.Name) ? Path.GetFileName(path) : file.Name,
            Order = file.Order,
            Url = file.Url ?? string.Empty,
            Headers = FileModelMapper.ToModel(file.Headers),
            Auth = FileModelMapper.ToModel(file.Auth),
            OperationName = string.IsNullOrWhiteSpace(file.OperationName) ? null : file.OperationName,
            Query = file.Query ?? string.Empty,
            VariablesJson = file.GraphQlVariables ?? string.Empty,
            Variables = FileModelMapper.ToModel(file.Variables),
            Scripts = FileModelMapper.ToModel(file.Scripts),
        };
    }

    public bool Write(string path, RequestItem request)
    {
        if (request is not GraphQlRequestItem gql)
            throw new ArgumentException($"Expected {nameof(GraphQlRequestItem)}, got {request.GetType().Name}.", nameof(request));

        GraphQlRequestFile file = new()
        {
            Kind = Kind,
            Name = gql.Name,
            Order = gql.Order,
            Url = gql.Url,
            Headers = FileModelMapper.ToFile(gql.Headers),
            Auth = FileModelMapper.ToFile(gql.Auth),
            OperationName = string.IsNullOrWhiteSpace(gql.OperationName) ? null : gql.OperationName,
            Query = string.IsNullOrWhiteSpace(gql.Query) ? null : GrpcRequestFileCodec.EnsureTrailingNewLine(gql.Query),
            GraphQlVariables = string.IsNullOrWhiteSpace(gql.VariablesJson) ? null : GrpcRequestFileCodec.EnsureTrailingNewLine(gql.VariablesJson),
            Variables = FileModelMapper.ToFile(gql.Variables),
            Scripts = FileModelMapper.ToFile(gql.Scripts),
        };
        return _yaml.Write(path, file);
    }
}
