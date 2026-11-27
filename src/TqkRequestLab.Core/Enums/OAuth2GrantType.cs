namespace TqkRequestLab.Core.Enums;

/// <summary>Kiểu cấp token OAuth2. Giá trị ghi ra YAML là tên camelCase.</summary>
public enum OAuth2GrantType
{
    ClientCredentials,

    /// <summary>Authorization code + PKCE qua trình duyệt hệ thống và redirect loopback.</summary>
    AuthorizationCode,
}
