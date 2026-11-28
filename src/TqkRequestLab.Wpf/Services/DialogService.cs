using System.Windows;
using Microsoft.Win32;
using TqkRequestLab.Wpf.Interfaces;

namespace TqkRequestLab.Wpf.Services;

/// <summary>Cài <see cref="IDialogService"/> bằng hộp thoại WPF, gắn với cửa sổ chủ.</summary>
public class DialogService : IDialogService
{
    private readonly Window _owner;

    public DialogService(Window owner)
    {
        _owner = owner;
    }

    /// <summary>Cửa sổ đang active của app (vd cửa sổ environment đang mở modal), để hộp thoại con hiện đè lên đúng nó.</summary>
    private Window ActiveOwner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? _owner;

    public string? PickFolder(string title)
    {
        OpenFolderDialog dialog = new() { Title = title };
        return dialog.ShowDialog(_owner) == true ? dialog.FolderName : null;
    }

    public string? Prompt(string title, string message, string defaultValue)
    {
        PromptWindow window = new(title, message, defaultValue) { Owner = ActiveOwner };
        return window.ShowDialog() == true ? window.Value : null;
    }

    public string? PromptMultiline(string title, string message)
    {
        TextInputWindow window = new(title, message) { Owner = _owner };
        return window.ShowDialog() == true ? window.Value : null;
    }

    public string? PickOpenFile(string title, string filter)
    {
        OpenFileDialog dialog = new() { Title = title, Filter = filter };
        return dialog.ShowDialog(_owner) == true ? dialog.FileName : null;
    }

    public (string Path, int FilterIndex)? PickSaveFile(string title, string filter, string defaultFileName)
    {
        SaveFileDialog dialog = new() { Title = title, Filter = filter, FileName = defaultFileName, AddExtension = true };
        return dialog.ShowDialog(_owner) == true ? (dialog.FileName, dialog.FilterIndex) : null;
    }

    public void SetClipboardText(string text) => Clipboard.SetText(text);

    public void ShowRunner(ViewModels.RunnerViewModel viewModel) => new RunnerWindow(viewModel) { Owner = _owner }.Show();

    public void ShowGit(ViewModels.GitViewModel viewModel) => new GitWindow(viewModel) { Owner = _owner }.Show();

    public void ShowMcpServer(ViewModels.McpServerViewModel viewModel) => new McpServerWindow(viewModel) { Owner = _owner }.ShowDialog();

    public void ShowEnvironments(ViewModels.EnvironmentEditorViewModel viewModel) => new EnvironmentWindow(viewModel) { Owner = _owner }.ShowDialog();

    public Enums.ConflictChoice ResolveConflict(ViewModels.ConflictViewModel viewModel)
    {
        ConflictWindow window = new(viewModel) { Owner = _owner };
        window.ShowDialog();
        return window.Choice;
    }

    public bool Confirm(string message)
        => MessageBox.Show(ActiveOwner, message, "TqkRequestLab", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void ShowInfo(string message)
        => MessageBox.Show(ActiveOwner, message, "TqkRequestLab", MessageBoxButton.OK, MessageBoxImage.Information);

    public void ShowError(string message)
        => MessageBox.Show(ActiveOwner, message, "TqkRequestLab", MessageBoxButton.OK, MessageBoxImage.Error);
}
