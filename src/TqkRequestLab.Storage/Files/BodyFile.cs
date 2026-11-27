using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

internal class BodyFile
{
    [YamlMember(Order = 0)] public string? Type { get; set; }
    [YamlMember(Order = 1, ScalarStyle = ScalarStyle.Literal)] public string? Content { get; set; }
}
