using System.Diagnostics;
using TqkRequestLab.Automation.OAuth2.Interfaces;

namespace TqkRequestLab.Automation.OAuth2;

/// <summary>Mở URL bằng trình duyệt mặc định của hệ thống (shell execute).</summary>
public class SystemBrowserLauncher : IBrowserLauncher
{
    public void Open(Uri uri)
    {
        using Process? process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}
