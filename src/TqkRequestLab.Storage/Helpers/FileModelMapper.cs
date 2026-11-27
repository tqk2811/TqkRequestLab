using System.Text.Json;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage.Files;

namespace TqkRequestLab.Storage.Helpers;

/// <summary>Chuyển giữa DTO file và model Core cho các phần dùng chung (auth, dictionary, enum).</summary>
internal static class FileModelMapper
{
    public static Dictionary<string, string> ToModel(Dictionary<string, string>? dict)
        => dict is null ? new() : new(dict);

    public static Dictionary<string, string>? ToFile(Dictionary<string, string> dict)
        => dict.Count == 0 ? null : new(dict);

    /// <summary>Tên enum dạng camelCase như ghi trong YAML (vd <c>apiKey</c>).</summary>
    public static string EnumToFile<T>(T value) where T : struct, Enum
        => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    public static T EnumToModel<T>(string? value, T fallback) where T : struct, Enum
        => !string.IsNullOrWhiteSpace(value) && Enum.TryParse(value.Replace("-", "").Replace("_", ""), true, out T parsed)
            ? parsed
            : fallback;

    public static AuthSettings ToModel(AuthFile? file)
    {
        if (file is null) return new AuthSettings();
        return new AuthSettings
        {
            Type = EnumToModel(file.Type, AuthType.Inherit),
            Username = file.Username,
            Password = file.Password,
            Token = file.Token,
            Key = file.Key,
            Value = file.Value,
            In = EnumToModel(file.In, ApiKeyLocation.Header),
            GrantType = EnumToModel(file.GrantType, OAuth2GrantType.ClientCredentials),
            TokenUrl = file.TokenUrl,
            AuthorizationUrl = file.AuthorizationUrl,
            ClientId = file.ClientId,
            ClientSecret = file.ClientSecret,
            Scope = file.Scope,
            RedirectUri = file.RedirectUri,
        };
    }

    public static RequestScripts ToModel(ScriptsFile? file) => new() { PreRequest = file?.PreRequest, Test = file?.Test };

    public static ScriptsFile? ToFile(RequestScripts scripts) => scripts.IsEmpty
        ? null
        : new ScriptsFile { PreRequest = NullIfBlank(scripts.PreRequest), Test = NullIfBlank(scripts.Test) };

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>Chỉ ghi các trường thuộc kiểu auth đang chọn; <see cref="AuthType.Inherit"/> thì bỏ hẳn khoá.</summary>
    public static AuthFile? ToFile(AuthSettings auth) => auth.Type switch
    {
        AuthType.Inherit => null,
        AuthType.None => new AuthFile { Type = EnumToFile(auth.Type) },
        AuthType.Basic => new AuthFile { Type = EnumToFile(auth.Type), Username = auth.Username, Password = auth.Password },
        AuthType.Bearer => new AuthFile { Type = EnumToFile(auth.Type), Token = auth.Token },
        AuthType.ApiKey => new AuthFile
        {
            Type = EnumToFile(auth.Type),
            Key = auth.Key,
            Value = auth.Value,
            In = EnumToFile(auth.In),
        },
        AuthType.OAuth2 => new AuthFile
        {
            Type = EnumToFile(auth.Type),
            GrantType = EnumToFile(auth.GrantType),
            TokenUrl = auth.TokenUrl,
            AuthorizationUrl = auth.GrantType == OAuth2GrantType.AuthorizationCode ? auth.AuthorizationUrl : null,
            ClientId = auth.ClientId,
            ClientSecret = auth.ClientSecret,
            Scope = auth.Scope,
            RedirectUri = auth.GrantType == OAuth2GrantType.AuthorizationCode ? auth.RedirectUri : null,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(auth), auth.Type, "Unknown auth type."),
    };
}
