namespace TqkRequestLab.Wpf.Interfaces;

/// <summary>Hộp thoại do View cài đặt, để ViewModel không phụ thuộc WPF.</summary>
public interface IDialogService
{
    /// <returns>null nếu người dùng huỷ.</returns>
    string? PickFolder(string title);

    /// <returns>null nếu người dùng huỷ.</returns>
    string? Prompt(string title, string message, string defaultValue);

    /// <returns>null nếu người dùng huỷ.</returns>
    string? PromptMultiline(string title, string message);

    /// <param name="filter">Bộ lọc kiểu <c>OpenFileDialog.Filter</c>.</param>
    /// <returns>null nếu người dùng huỷ.</returns>
    string? PickOpenFile(string title, string filter);

    /// <returns>Đường dẫn và chỉ số bộ lọc đã chọn (bắt đầu từ 1); null nếu người dùng huỷ.</returns>
    (string Path, int FilterIndex)? PickSaveFile(string title, string filter, string defaultFileName);

    void SetClipboardText(string text);

    /// <summary>Mở cửa sổ chạy collection (không modal).</summary>
    void ShowRunner(ViewModels.RunnerViewModel viewModel);

    /// <summary>Mở cửa sổ git (không modal).</summary>
    void ShowGit(ViewModels.GitViewModel viewModel);

    void ShowInfo(string message);

    void ShowError(string message);
}
