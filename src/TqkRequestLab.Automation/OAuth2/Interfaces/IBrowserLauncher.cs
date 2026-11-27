namespace TqkRequestLab.Automation.OAuth2.Interfaces;

/// <summary>Mở trang đăng nhập OAuth2. App/CLI mở trình duyệt hệ thống; test thì gọi thẳng bằng HttpClient.</summary>
public interface IBrowserLauncher
{
    void Open(Uri uri);
}
