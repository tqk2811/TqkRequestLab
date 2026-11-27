using YamlDotNet.Serialization;

namespace TqkRequestLab.Storage.Files;

internal class AuthFile
{
    [YamlMember(Order = 0)] public string? Type { get; set; }
    [YamlMember(Order = 1)] public string? Username { get; set; }
    [YamlMember(Order = 2)] public string? Password { get; set; }
    [YamlMember(Order = 3)] public string? Token { get; set; }
    [YamlMember(Order = 4)] public string? Key { get; set; }
    [YamlMember(Order = 5)] public string? Value { get; set; }
    [YamlMember(Order = 6)] public string? In { get; set; }
    [YamlMember(Order = 7)] public string? GrantType { get; set; }
    [YamlMember(Order = 8)] public string? TokenUrl { get; set; }
    [YamlMember(Order = 9)] public string? AuthorizationUrl { get; set; }
    [YamlMember(Order = 10)] public string? ClientId { get; set; }
    [YamlMember(Order = 11)] public string? ClientSecret { get; set; }
    [YamlMember(Order = 12)] public string? Scope { get; set; }
    [YamlMember(Order = 13)] public string? RedirectUri { get; set; }
}
