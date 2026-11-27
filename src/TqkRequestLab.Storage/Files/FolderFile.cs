using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

internal class FolderFile
{
    [YamlMember(Order = 0)] public string? Name { get; set; }
    [YamlMember(Order = 1)] public int Order { get; set; }
    [YamlMember(Order = 2)] public Dictionary<string, string>? Headers { get; set; }
    [YamlMember(Order = 3)] public AuthFile? Auth { get; set; }
    [YamlMember(Order = 4)] public Dictionary<string, string>? Variables { get; set; }
}
