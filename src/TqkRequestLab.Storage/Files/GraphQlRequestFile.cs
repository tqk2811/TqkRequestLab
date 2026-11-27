using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

/// <summary>Dạng lưu của <c>*.gql.yaml</c>.</summary>
internal class GraphQlRequestFile
{
    [YamlMember(Order = 0)] public string? Kind { get; set; }
    [YamlMember(Order = 1)] public string? Name { get; set; }
    [YamlMember(Order = 2)] public int Order { get; set; }
    [YamlMember(Order = 3)] public string? Url { get; set; }
    [YamlMember(Order = 4)] public Dictionary<string, string>? Headers { get; set; }
    [YamlMember(Order = 5)] public AuthFile? Auth { get; set; }
    [YamlMember(Order = 6)] public string? OperationName { get; set; }
    [YamlMember(Order = 7, ScalarStyle = ScalarStyle.Literal)] public string? Query { get; set; }
    [YamlMember(Order = 8, Alias = "graphqlVariables", ScalarStyle = ScalarStyle.Literal)] public string? GraphQlVariables { get; set; }
    [YamlMember(Order = 9)] public Dictionary<string, string>? Variables { get; set; }
    [YamlMember(Order = 100)] public ScriptsFile? Scripts { get; set; }
}
