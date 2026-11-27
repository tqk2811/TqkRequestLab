namespace TqkRequestLab.Automation.OAuth2;

/// <summary>Không lấy được token OAuth2 (cấu hình thiếu, server từ chối, người dùng huỷ đăng nhập...).</summary>
public class OAuth2Exception : Exception
{
    public OAuth2Exception(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
