using CommunityToolkit.Mvvm.ComponentModel;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Một dòng header có thể sửa.</summary>
public partial class KeyValueRowViewModel : ObservableObject
{
    [ObservableProperty]
    private string _key = string.Empty;

    [ObservableProperty]
    private string _value = string.Empty;
}
