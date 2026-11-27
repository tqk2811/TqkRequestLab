using CommunityToolkit.Mvvm.ComponentModel;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Một mục có ô tick (vd file <c>.proto</c> được chọn).</summary>
public partial class SelectableItemViewModel : ObservableObject
{
    public SelectableItemViewModel(string value, bool isSelected, bool exists = true)
    {
        Value = value;
        _isSelected = isSelected;
        Exists = exists;
    }

    public string Value { get; }

    /// <summary>false khi request trỏ tới file không còn trên đĩa.</summary>
    public bool Exists { get; }

    [ObservableProperty] private bool _isSelected;
}
