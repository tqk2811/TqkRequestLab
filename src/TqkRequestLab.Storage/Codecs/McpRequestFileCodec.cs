using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage.Files;
using TqkRequestLab.Storage.Helpers;
using TqkRequestLab.Storage.Interfaces;

namespace TqkRequestLab.Storage.Codecs;

/// <summary>Codec cho request <c>kind: mcp</c> (file <c>*.mcp.yaml</c>).</summary>
public class McpRequestFileCodec : IRequestFileCodec
{
    private readonly YamlFileAccess _yaml;

    public McpRequestFileCodec(YamlFileAccess yaml)
    {
        _yaml = yaml;
    }

    public string Kind => McpRequestItem.KindName;

    public string FileSuffix => WorkspaceLayout.McpFileSuffix;

    public RequestItem Read(string path)
    {
        McpRequestFile file = _yaml.Read<McpRequestFile>(path) ?? new McpRequestFile();
        return new McpRequestItem
        {
            Name = string.IsNullOrWhiteSpace(file.Name) ? Path.GetFileName(path) : file.Name,
            Order = file.Order,
            Transport = FileModelMapper.EnumToModel(file.Transport, string.IsNullOrEmpty(file.Url) ? McpTransportType.Stdio : McpTransportType.Http),
            Command = file.Command ?? string.Empty,
            Arguments = file.Args ?? new(),
            WorkingDirectory = file.WorkingDirectory,
            EnvironmentVariables = FileModelMapper.ToModel(file.Env),
            Url = file.Url ?? string.Empty,
            Headers = FileModelMapper.ToModel(file.Headers),
            Operation = FileModelMapper.EnumToModel(file.Operation, McpOperation.ListTools),
            Target = file.Target ?? string.Empty,
            ArgumentsJson = file.Arguments ?? "{}",
            Variables = FileModelMapper.ToModel(file.Variables),
            Scripts = FileModelMapper.ToModel(file.Scripts),
        };
    }

    public bool Write(string path, RequestItem request)
    {
        if (request is not McpRequestItem mcp)
            throw new ArgumentException($"Expected {nameof(McpRequestItem)}, got {request.GetType().Name}.", nameof(request));

        bool stdio = mcp.Transport == McpTransportType.Stdio;
        bool hasArgs = mcp.Operation is McpOperation.CallTool or McpOperation.GetPrompt;
        McpRequestFile file = new()
        {
            Kind = Kind,
            Name = mcp.Name,
            Order = mcp.Order,
            Transport = FileModelMapper.EnumToFile(mcp.Transport),
            Command = stdio ? mcp.Command : null,
            Args = stdio && mcp.Arguments.Count > 0 ? new(mcp.Arguments) : null,
            WorkingDirectory = stdio && !string.IsNullOrEmpty(mcp.WorkingDirectory) ? mcp.WorkingDirectory : null,
            Env = stdio ? FileModelMapper.ToFile(mcp.EnvironmentVariables) : null,
            Url = stdio ? null : mcp.Url,
            Headers = stdio ? null : FileModelMapper.ToFile(mcp.Headers),
            Operation = FileModelMapper.EnumToFile(mcp.Operation),
            Target = string.IsNullOrEmpty(mcp.Target) ? null : mcp.Target,
            Arguments = hasArgs && !string.IsNullOrWhiteSpace(mcp.ArgumentsJson) && mcp.ArgumentsJson.Trim() != "{}"
                ? GrpcRequestFileCodec.EnsureTrailingNewLine(mcp.ArgumentsJson)
                : null,
            Variables = FileModelMapper.ToFile(mcp.Variables),
            Scripts = FileModelMapper.ToFile(mcp.Scripts),
        };
        return _yaml.Write(path, file);
    }
}
