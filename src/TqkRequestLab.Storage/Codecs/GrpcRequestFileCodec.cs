using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage.Files;
using TqkRequestLab.Storage.Helpers;
using TqkRequestLab.Storage.Interfaces;

namespace TqkRequestLab.Storage.Codecs;

/// <summary>Codec cho request <c>kind: grpc</c> (file <c>*.grpc.yaml</c>).</summary>
public class GrpcRequestFileCodec : IRequestFileCodec
{
    private readonly YamlFileAccess _yaml;

    public GrpcRequestFileCodec(YamlFileAccess yaml)
    {
        _yaml = yaml;
    }

    public string Kind => GrpcRequestItem.KindName;

    public string FileSuffix => WorkspaceLayout.GrpcFileSuffix;

    public RequestItem Read(string path)
    {
        GrpcRequestFile file = _yaml.Read<GrpcRequestFile>(path) ?? new GrpcRequestFile();
        return new GrpcRequestItem
        {
            Name = string.IsNullOrWhiteSpace(file.Name) ? Path.GetFileName(path) : file.Name,
            Order = file.Order,
            Url = file.Url ?? string.Empty,
            Source = FileModelMapper.EnumToModel(file.Source, file.ProtoFiles is { Count: > 0 } ? GrpcDescriptorSource.ProtoFiles : GrpcDescriptorSource.Reflection),
            ProtoFiles = file.ProtoFiles ?? new(),
            Service = file.Service ?? string.Empty,
            Method = file.Method ?? string.Empty,
            Metadata = FileModelMapper.ToModel(file.Metadata),
            IgnoreCertificateErrors = file.IgnoreCertificateErrors ?? false,
            DeadlineSeconds = file.DeadlineSeconds,
            Body = file.Body ?? "{}",
            Variables = FileModelMapper.ToModel(file.Variables),
            Scripts = FileModelMapper.ToModel(file.Scripts),
        };
    }

    public bool Write(string path, RequestItem request)
    {
        if (request is not GrpcRequestItem grpc)
            throw new ArgumentException($"Expected {nameof(GrpcRequestItem)}, got {request.GetType().Name}.", nameof(request));

        GrpcRequestFile file = new()
        {
            Kind = Kind,
            Name = grpc.Name,
            Order = grpc.Order,
            Url = grpc.Url,
            Source = FileModelMapper.EnumToFile(grpc.Source),
            ProtoFiles = grpc.Source == GrpcDescriptorSource.ProtoFiles && grpc.ProtoFiles.Count > 0 ? new(grpc.ProtoFiles) : null,
            Service = string.IsNullOrEmpty(grpc.Service) ? null : grpc.Service,
            Method = string.IsNullOrEmpty(grpc.Method) ? null : grpc.Method,
            Metadata = FileModelMapper.ToFile(grpc.Metadata),
            IgnoreCertificateErrors = grpc.IgnoreCertificateErrors ? true : null,
            DeadlineSeconds = grpc.DeadlineSeconds,
            Body = string.IsNullOrWhiteSpace(grpc.Body) ? null : EnsureTrailingNewLine(grpc.Body),
            Variables = FileModelMapper.ToFile(grpc.Variables),
            Scripts = FileModelMapper.ToFile(grpc.Scripts),
        };
        return _yaml.Write(path, file);
    }

    /// <summary>Khối literal của YAML giữ nguyên dòng cuối; thêm xuống dòng để không sinh <c>|-</c> lúc có lúc không.</summary>
    internal static string EnsureTrailingNewLine(string s) => s.EndsWith('\n') ? s : s + "\n";
}
