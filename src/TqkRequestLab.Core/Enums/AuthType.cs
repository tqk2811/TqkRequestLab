namespace TqkRequestLab.Core.Enums;

/// <summary>Kiểu xác thực của request/folder. Giá trị ghi ra YAML là tên camelCase.</summary>
public enum AuthType
{
    /// <summary>Không đặt auth ở cấp này: lấy theo folder cha (giá trị mặc định khi thiếu khoá <c>auth</c>).</summary>
    Inherit,
    None,
    Basic,
    Bearer,
    ApiKey,

    /// <summary>OAuth 2.0: lấy access token rồi gửi như Bearer.</summary>
    OAuth2,
}
