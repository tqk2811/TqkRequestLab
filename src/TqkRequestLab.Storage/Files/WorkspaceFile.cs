using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

internal class WorkspaceFile
{
    [YamlMember(Order = 0)] public string? Name { get; set; }
    [YamlMember(Order = 1)] public int FormatVersion { get; set; }
    [YamlMember(Order = 2)] public Dictionary<string, string>? Variables { get; set; }
}
