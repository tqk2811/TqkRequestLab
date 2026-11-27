using CommunityToolkit.Mvvm.ComponentModel;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Nút trong cây workspace.</summary>
public abstract partial class TreeNodeViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isSelected;

    public abstract string DisplayName { get; }

    /// <summary>Đường dẫn dùng để chọn lại sau khi nạp lại cây.</summary>
    public abstract string Path { get; }
}
