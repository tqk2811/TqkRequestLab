using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

/// <summary>Dạng lưu của <c>*.mcp.yaml</c>. Chỉ ghi các khoá của transport đang chọn.</summary>
internal class McpRequestFile
{
    [YamlMember(Order = 0)] public string? Kind { get; set; }
    [YamlMember(Order = 1)] public string? Name { get; set; }
    [YamlMember(Order = 2)] public int Order { get; set; }
    [YamlMember(Order = 3)] public string? Transport { get; set; }
    [YamlMember(Order = 4)] public string? Command { get; set; }
    [YamlMember(Order = 5)] public List<string>? Args { get; set; }
    [YamlMember(Order = 6)] public string? WorkingDirectory { get; set; }
    [YamlMember(Order = 7)] public Dictionary<string, string>? Env { get; set; }
    [YamlMember(Order = 8)] public string? Url { get; set; }
    [YamlMember(Order = 9)] public Dictionary<string, string>? Headers { get; set; }
    [YamlMember(Order = 10)] public string? Operation { get; set; }
    [YamlMember(Order = 11)] public string? Target { get; set; }
    [YamlMember(Order = 12, ScalarStyle = ScalarStyle.Literal)] public string? Arguments { get; set; }
    [YamlMember(Order = 13)] public Dictionary<string, string>? Variables { get; set; }
    [YamlMember(Order = 100)] public ScriptsFile? Scripts { get; set; }
}
