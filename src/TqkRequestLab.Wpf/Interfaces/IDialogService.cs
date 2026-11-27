namespace TqkRequestLab.Wpf.Interfaces;

/// <summary>Hộp thoại do View cài đặt, để ViewModel không phụ thuộc WPF.</summary>
public interface IDialogService
{
    /// <returns>null nếu người dùng huỷ.</returns>
    string? PickFolder(string title);

    /// <returns>null nếu người dùng huỷ.</returns>
    string? Prompt(string title, string message, string defaultValue);

    void ShowError(string message);
}
