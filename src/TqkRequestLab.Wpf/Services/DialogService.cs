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

    public string? PickFolder(string title)
    {
        OpenFolderDialog dialog = new() { Title = title };
        return dialog.ShowDialog(_owner) == true ? dialog.FolderName : null;
    }

    public string? Prompt(string title, string message, string defaultValue)
    {
        PromptWindow window = new(title, message, defaultValue) { Owner = _owner };
        return window.ShowDialog() == true ? window.Value : null;
    }

    public void ShowError(string message)
        => MessageBox.Show(_owner, message, "TqkRequestLab", MessageBoxButton.OK, MessageBoxImage.Error);
}
