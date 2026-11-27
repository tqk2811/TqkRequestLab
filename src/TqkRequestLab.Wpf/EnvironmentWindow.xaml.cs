using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf;

/// <summary>Cửa sổ sửa environment/biến/secret (modal). Đóng khi còn sửa chưa lưu thì hỏi lại; đóng thì dispose ViewModel.</summary>
public partial class EnvironmentWindow : Window
{
    private readonly EnvironmentEditorViewModel _viewModel;
    private bool _saved;

    public EnvironmentWindow(EnvironmentEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Closed += (_, _) => viewModel.Dispose();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Hộp thoại xác nhận là đồng bộ và không gọi Close() bên trong Closing.
        if (!_saved && !_viewModel.ConfirmClose()) e.Cancel = true;
        base.OnClosing(e);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.Save()) return;
        _saved = true;
        Close();
    }

    /// <summary>Vào ô sửa giá trị thì focus và chọn hết, để gõ đè được ngay (giá trị secret đang bị che).</summary>
    private void OnEditorLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.Focus();
            box.SelectAll();
        }
    }
}
