using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

/// <summary>Dạng lưu của <c>*.grpc.yaml</c>. Thứ tự khoá cố định theo <see cref="YamlMemberAttribute.Order"/>.</summary>
internal class GrpcRequestFile
{
    [YamlMember(Order = 0)] public string? Kind { get; set; }
    [YamlMember(Order = 1)] public string? Name { get; set; }
    [YamlMember(Order = 2)] public int Order { get; set; }
    [YamlMember(Order = 3)] public string? Url { get; set; }
    [YamlMember(Order = 4)] public string? Source { get; set; }
    [YamlMember(Order = 5)] public List<string>? ProtoFiles { get; set; }
    [YamlMember(Order = 6)] public string? Service { get; set; }
    [YamlMember(Order = 7)] public string? Method { get; set; }
    [YamlMember(Order = 8)] public Dictionary<string, string>? Metadata { get; set; }
    [YamlMember(Order = 9)] public bool? IgnoreCertificateErrors { get; set; }
    [YamlMember(Order = 10)] public int? DeadlineSeconds { get; set; }
    [YamlMember(Order = 11, ScalarStyle = ScalarStyle.Literal)] public string? Body { get; set; }
    [YamlMember(Order = 12)] public Dictionary<string, string>? Variables { get; set; }
    [YamlMember(Order = 100)] public ScriptsFile? Scripts { get; set; }
}
