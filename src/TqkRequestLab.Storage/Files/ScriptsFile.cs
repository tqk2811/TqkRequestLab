using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

internal class ScriptsFile
{
    [YamlMember(Order = 0, ScalarStyle = ScalarStyle.Literal)] public string? PreRequest { get; set; }
    [YamlMember(Order = 1, ScalarStyle = ScalarStyle.Literal)] public string? Test { get; set; }
}
