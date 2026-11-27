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

    public AuthSettings Clone() => (AuthSettings)MemberwiseClone();
}
