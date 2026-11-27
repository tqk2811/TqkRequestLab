using System.Windows;
using TqkRequestLab.Wpf.Helpers;

namespace TqkRequestLab.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShiftWheelScrollHelper.Register();
        MainWindow window = new();
        window.Show();
        // Đối số đầu tiên (nếu có) là thư mục workspace cần mở.
        if (e.Args.Length > 0) window.OpenWorkspace(e.Args[0]);
    }
}
