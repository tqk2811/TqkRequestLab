using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Hộp thoại khi request đang sửa (chưa lưu) bị đổi hoặc xoá trên đĩa.</summary>
public partial class ConflictViewModel : ObservableObject
{
    public ConflictViewModel(string fileName, string diffText, bool deletedOnDisk)
    {
        FileName = fileName;
        DiffText = diffText;
        DeletedOnDisk = deletedOnDisk;
    }

    public string FileName { get; }

    /// <summary>Unified diff: bản trên đĩa (---) so với bản đang sửa (+++).</summary>
    public string DiffText { get; }

    public bool DeletedOnDisk { get; }

    public string Message => LocalizationManager.Instance.Format(DeletedOnDisk ? "Conflict.MessageDeleted" : "Conflict.Message", FileName);

    [ObservableProperty] private bool _showDiff;

    /// <summary>Gọi khi đổi ngôn ngữ lúc hộp thoại đang mở.</summary>
    public void RefreshTexts() => OnPropertyChanged(nameof(Message));
}
