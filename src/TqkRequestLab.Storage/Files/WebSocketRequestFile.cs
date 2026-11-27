using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

/// <summary>Dạng lưu của <c>*.ws.yaml</c>.</summary>
internal class WebSocketRequestFile
{
    [YamlMember(Order = 0)] public string? Kind { get; set; }
    [YamlMember(Order = 1)] public string? Name { get; set; }
    [YamlMember(Order = 2)] public int Order { get; set; }
    [YamlMember(Order = 3)] public string? Url { get; set; }
    [YamlMember(Order = 4)] public List<string>? Subprotocols { get; set; }
    [YamlMember(Order = 5)] public Dictionary<string, string>? Headers { get; set; }
    [YamlMember(Order = 6)] public AuthFile? Auth { get; set; }
    [YamlMember(Order = 7)] public string? MessageType { get; set; }
    [YamlMember(Order = 8, ScalarStyle = ScalarStyle.Literal)] public string? Message { get; set; }
    [YamlMember(Order = 9)] public Dictionary<string, string>? Variables { get; set; }
    [YamlMember(Order = 100)] public ScriptsFile? Scripts { get; set; }
}
