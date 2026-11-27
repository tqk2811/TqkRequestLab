using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

/// <summary>Dạng lưu của <c>*.sse.yaml</c>; cùng khoá với <see cref="HttpRequestFile"/>.</summary>
internal class SseRequestFile
{
    [YamlMember(Order = 0)] public string? Kind { get; set; }
    [YamlMember(Order = 1)] public string? Name { get; set; }
    [YamlMember(Order = 2)] public int Order { get; set; }
    [YamlMember(Order = 3)] public string? Method { get; set; }
    [YamlMember(Order = 4)] public string? Url { get; set; }
    [YamlMember(Order = 5)] public Dictionary<string, string>? Headers { get; set; }
    [YamlMember(Order = 6)] public BodyFile? Body { get; set; }
    [YamlMember(Order = 7)] public AuthFile? Auth { get; set; }
    [YamlMember(Order = 8)] public Dictionary<string, string>? Variables { get; set; }
    [YamlMember(Order = 100)] public ScriptsFile? Scripts { get; set; }
}
