using System.Globalization;
using System.IO;
using System.Windows;
using TqkRequestLab.Wpf.Diagnostics;
using TqkRequestLab.Wpf.Helpers;
using TqkRequestLab.Wpf.Localization;
using TqkRequestLab.Wpf.Settings;
using TqkRequestLab.Wpf.Settings.Models;

namespace TqkRequestLab.Wpf;

public partial class App : Application
{
    private ThemeManager? _themes;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Tiến trình con (server MCP stdio) chết theo app kể cả khi app thoát đột ngột.
        ChildProcessJob.Attach();
        ShiftWheelScrollHelper.Register();
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        if (e.Args.Length >= 2 && e.Args[0] == SnapshotRenderer.Switch)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int exitCode = 0;
            try
            {
                new SnapshotRenderer(this, e.Args[1], e.Args.Length >= 3 ? e.Args[2] : null).Run();
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(e.Args[1], "error.txt"), ex.ToString());
                exitCode = 1;
            }
            Shutdown(exitCode);
            return;
        }

        UserSettingsStore settingsStore = new();
        UserSettings settings = settingsStore.Load();
        _themes = new ThemeManager(this) { Theme = settings.Theme };
        LocalizationManager.Instance.Culture = CultureInfo.GetCultureInfo(
            LocalizationManager.SupportedLanguages.Contains(settings.Language) ? settings.Language : "en");

        MainWindow window = new(settingsStore, settings, _themes);
        window.Show();
        // Đối số đầu tiên (nếu có) là thư mục workspace cần mở; không có thì mở lại workspace gần nhất.
        string? path = e.Args.Length > 0 ? e.Args[0] : settings.LastWorkspace;
        if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) window.OpenWorkspace(path);
        // MCP server bật sẵn trong cài đặt thì chạy luôn (lỗi như trùng cổng hiện ở trạng thái, không chặn mở app).
        _ = window.StartMcpIfEnabledAsync();
    }

    /// <summary>Lỗi không lường trước trên UI thread: báo người dùng và chạy tiếp thay vì đóng app (trừ lỗi nghiêm trọng).</summary>
    private void OnDispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        if (ExceptionHelper.IsFatal(e.Exception)) return;
        e.Handled = true;
        MessageBox.Show(MainWindow, LocalizationManager.Instance.Format("Error.Unexpected", e.Exception.Message),
            "TqkRequestLab", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _themes?.Dispose();
        base.OnExit(e);
    }
}
