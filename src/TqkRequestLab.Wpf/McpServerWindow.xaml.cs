using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf;

/// <summary>Cài đặt MCP server nhúng. Không sở hữu <see cref="McpServerViewModel"/> (của <see cref="MainViewModel"/>).</summary>
public partial class McpServerWindow : Window
{
    public McpServerWindow(McpServerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    /// <summary>Enter trong ô cổng áp ngay giá trị (binding chỉ đẩy khi rời ô).</summary>
    private void OnPortKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        BindingOperations.GetBindingExpression(PortBox, System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        e.Handled = true;
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        // Đóng bằng nút/Esc: áp giá trị cổng đang gõ dở trước.
        BindingOperations.GetBindingExpression(PortBox, System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        Close();
    }
}
