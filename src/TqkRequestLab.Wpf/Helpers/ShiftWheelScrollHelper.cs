using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace TqkRequestLab.Wpf.Helpers;

/// <summary>Shift + lăn chuột cuộn ngang cho mọi DataGrid/ListBox/TreeView/TextBox (đăng ký một lần cho cả app).</summary>
public static class ShiftWheelScrollHelper
{
    public static void Register()
    {
        foreach (Type type in new[] { typeof(DataGrid), typeof(ListBox), typeof(TreeView), typeof(TextBoxBase), typeof(ICSharpCode.AvalonEdit.TextEditor) })
            EventManager.RegisterClassHandler(type, UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnPreviewMouseWheel));
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.Shift || sender is not DependencyObject d) return;
        ScrollViewer? viewer = FindScrollViewer(d);
        if (viewer is null || viewer.ScrollableWidth <= 0) return;
        viewer.ScrollToHorizontalOffset(viewer.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer sv) return sv;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            ScrollViewer? found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
            if (found is not null) return found;
        }
        return null;
    }
}
