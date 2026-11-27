using CommunityToolkit.Mvvm.ComponentModel;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Một biến trong cửa sổ sửa environment. Giá trị secret bị che khi hiển thị cho tới khi bật "hiện secret" hoặc sửa ô.</summary>
public partial class VariableRowViewModel : ObservableObject
{
    public const string Mask = "••••••••";

    public VariableRowViewModel(bool canBeSecret)
    {
        CanBeSecret = canBeSecret;
    }

    public bool CanBeSecret { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayValue))]
    private string _name = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayValue))]
    private string _value = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayValue))]
    private bool _isSecret;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayValue))]
    private bool _revealSecrets;

    /// <summary>Chữ hiện trong ô khi không sửa.</summary>
    public string DisplayValue => IsSecret && !RevealSecrets && Value.Length > 0 ? Mask : Value;
}
