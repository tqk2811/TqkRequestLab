using TqkRequestLab.Core.Enums;

namespace TqkRequestLab.Core.Models;

/// <summary>Cấu hình xác thực. Chuỗi có thể chứa biến <c>{{name}}</c>.</summary>
public class AuthSettings
{
    public AuthType Type { get; set; } = AuthType.Inherit;

    /// <summary>Basic.</summary>
    public string? Username { get; set; }

    /// <summary>Basic.</summary>
    public string? Password { get; set; }

    /// <summary>Bearer.</summary>
    public string? Token { get; set; }

    /// <summary>API key: tên header hoặc tên tham số query.</summary>
    public string? Key { get; set; }

    /// <summary>API key: giá trị.</summary>
    public string? Value { get; set; }

    /// <summary>API key: đặt ở header hay query.</summary>
    public ApiKeyLocation In { get; set; } = ApiKeyLocation.Header;

    /// <summary>OAuth2: kiểu cấp token.</summary>
    public OAuth2GrantType GrantType { get; set; } = OAuth2GrantType.ClientCredentials;

    /// <summary>OAuth2: endpoint lấy token.</summary>
    public string? TokenUrl { get; set; }

    /// <summary>OAuth2 authorization code: trang đăng nhập mở trong trình duyệt hệ thống.</summary>
    public string? AuthorizationUrl { get; set; }

    /// <summary>OAuth2.</summary>
    public string? ClientId { get; set; }

    /// <summary>OAuth2; client công khai (PKCE) thì để trống.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>OAuth2: scope cách nhau bởi khoảng trắng.</summary>
    public string? Scope { get; set; }

    /// <summary>OAuth2 authorization code: redirect loopback; trống thì dùng <c>http://127.0.0.1:&lt;cổng ngẫu nhiên&gt;/callback</c>.</summary>
    public string? RedirectUri { get; set; }

    public AuthSettings Clone() => (AuthSettings)MemberwiseClone();
}
