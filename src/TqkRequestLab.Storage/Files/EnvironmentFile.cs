using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

internal class EnvironmentFile
{
    [YamlMember(Order = 0)] public string? Name { get; set; }
    [YamlMember(Order = 1)] public Dictionary<string, string>? Variables { get; set; }
}
