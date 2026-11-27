using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

internal class SecretsFile
{
    [YamlMember(Order = 0)] public Dictionary<string, string>? Variables { get; set; }
    [YamlMember(Order = 1)] public Dictionary<string, Dictionary<string, string>>? Environments { get; set; }
}
