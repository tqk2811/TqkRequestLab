using TqkRequestLab.Automation.OAuth2.Interfaces;
using TqkRequestLab.Wpf.Helpers;

namespace TqkRequestLab.Wpf.Services;

/// <summary>
/// Mở trang đăng nhập OAuth2 bằng trình duyệt mặc định. Khởi động <c>explorer.exe &lt;url&gt;</c> NGOÀI job
/// KILL_ON_JOB_CLOSE của <see cref="ChildProcessJob"/>, để trình duyệt (và mọi tab người dùng mở sau đó) không bị đóng theo app.
/// </summary>
public class ShellBrowserLauncher : IBrowserLauncher
{
    public void Open(Uri uri)
    {
        string url = uri.AbsoluteUri;
        if (url.Contains('"')) throw new ArgumentException("URL must not contain quotes.", nameof(uri));
        string explorer = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        try
        {
            ChildProcessJob.StartOutsideJob($"\"{explorer}\" \"{url}\"");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Không tạo được tiến trình explorer (chính sách, môi trường lạ): để shell tự mở URL.
            using System.Diagnostics.Process? _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
    }
}
