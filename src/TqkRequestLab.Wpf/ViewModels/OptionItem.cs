using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Một lựa chọn trong ComboBox, nhãn lấy theo ngôn ngữ hiện tại và tự đổi khi đổi ngôn ngữ.</summary>
public class OptionItem<T> : ObservableObject
{
    private readonly string _labelKey;

    public OptionItem(T value, string labelKey)
    {
        Value = value;
        _labelKey = labelKey;
        LocalizationManager.Instance.CultureChanged += () => OnPropertyChanged(nameof(Label));
    }

    public T Value { get; }

    public string Label => LocalizationManager.Instance[_labelKey];

    /// <summary>Dùng làm tên cho UI Automation / trình đọc màn hình.</summary>
    public override string ToString() => Label;
}
