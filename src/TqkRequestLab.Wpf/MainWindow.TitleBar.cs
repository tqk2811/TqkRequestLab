using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace TqkRequestLab.Wpf;

/// <summary>
/// Title bar tự vẽ dùng <see cref="System.Windows.Shell.WindowChrome"/> (giữ WindowStyle chuẩn nên vẫn có Aero Snap, kéo thả,
/// double-click phóng to). Nút Max trả <c>HTMAXBUTTON</c> cho WM_NCHITTEST để Windows 11 hiện Snap Layouts khi rê chuột.
/// Khi phóng to, Windows đặt cửa sổ tràn ra ngoài màn hình đúng bằng bề dày khung resize; bù lại bằng Margin (đơn vị DIP, đã tính DPI).
/// </summary>
public partial class MainWindow
{
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCMOUSELEAVE = 0x02A2;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int WM_NCLBUTTONUP = 0x00A2;
    private const int HTMAXBUTTON = 9;

    private const string MaximizeGlyph = "";
    private const string RestoreGlyph = "";

    private void InitializeTitleBar()
    {
        StateChanged += (_, _) => UpdateMaximizedState();
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
        UpdateMaximizedState();
    }

    private void UpdateMaximizedState()
    {
        bool maximized = WindowState == WindowState.Maximized;
        Thickness frame = SystemParameters.WindowResizeBorderThickness;
        // WindowResizeBorderThickness chưa gồm padded border (4px vật lý ở 96 DPI) nên cộng thêm.
        double padded = 4 / VisualTreeHelper.GetDpi(this).DpiScaleX;
        RootGrid.Margin = maximized
            ? new Thickness(frame.Left + padded, frame.Top + padded, frame.Right + padded, frame.Bottom + padded)
            : new Thickness(0);
        MaxButton.Content = maximized ? RestoreGlyph : MaximizeGlyph;
        MaxButton.ToolTip = maximized ? "Restore" : "Maximize";
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void OnMaximizeClick(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnCloseClick(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void ToggleMaximize()
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_NCHITTEST:
                if (IsOverMaxButton(lParam))
                {
                    MaxButton.Tag = "Hover";
                    handled = true;
                    return HTMAXBUTTON;
                }
                MaxButton.Tag = null;
                break;
            case WM_NCMOUSELEAVE:
                MaxButton.Tag = null;
                break;
            case WM_NCLBUTTONDOWN when wParam.ToInt32() == HTMAXBUTTON:
                handled = true;
                break;
            case WM_NCLBUTTONUP when wParam.ToInt32() == HTMAXBUTTON:
                handled = true;
                ToggleMaximize();
                break;
        }
        return IntPtr.Zero;
    }

    private bool IsOverMaxButton(IntPtr lParam)
    {
        if (!MaxButton.IsVisible) return false;
        long value = lParam.ToInt64();
        // Toạ độ màn hình vật lý, có thể âm ở màn hình phụ nên ép kiểu short.
        Point screen = new((short)(value & 0xFFFF), (short)((value >> 16) & 0xFFFF));
        Point local = MaxButton.PointFromScreen(screen);
        return local.X >= 0 && local.Y >= 0 && local.X < MaxButton.ActualWidth && local.Y < MaxButton.ActualHeight;
    }
}
