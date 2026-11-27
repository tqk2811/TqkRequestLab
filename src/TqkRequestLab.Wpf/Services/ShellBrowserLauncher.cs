using System.Diagnostics;
using TqkRequestLab.Automation.OAuth2.Interfaces;

namespace TqkRequestLab.Wpf.Services;

/// <summary>
/// Mở trang đăng nhập OAuth2 qua <c>explorer.exe</c>: explorer chuyển URL cho shell đang chạy rồi thoát,
/// nên trình duyệt do shell khởi động chứ không phải tiến trình con của app, và không bị đóng theo job
/// KILL_ON_JOB_CLOSE của <see cref="Helpers.ChildProcessJob"/>.
/// </summary>
public class ShellBrowserLauncher : IBrowserLauncher
{
    public void Open(Uri uri)
    {
        using Process? process = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { uri.AbsoluteUri }, UseShellExecute = false });
    }
}
