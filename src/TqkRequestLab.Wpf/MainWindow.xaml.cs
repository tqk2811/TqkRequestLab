using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using TqkRequestLab.Wpf.Services;
using TqkRequestLab.Wpf.Settings;
using TqkRequestLab.Wpf.Settings.Models;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(UserSettingsStore settingsStore, UserSettings settings, ThemeManager themes)
    {
        InitializeComponent();
        _viewModel = new MainViewModel(new DialogService(this), Dispatcher, new SettingsViewModel(settingsStore, settings, themes));
        DataContext = _viewModel;
        InitializeTitleBar();
    }

    public void OpenWorkspace(string path) => _viewModel.OpenWorkspace(path);

    public Task StartMcpIfEnabledAsync() => _viewModel.Mcp.StartIfEnabledAsync();

    private void OnTreeSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeNodeViewModel node) _viewModel.SelectedNode = node;
    }

    /// <summary>Ctrl+Enter bắt ở Preview vì AvalonEdit/TextBox tự xử lý Enter trước KeyBinding của Window.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_viewModel.SendCommand.CanExecute(null)) _viewModel.SendCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _viewModel.SaveCurrent();
        _viewModel.Dispose();
    }
}
