using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace TqkRequestLab.Wpf.Localization;

/// <summary>
/// Nguồn chuỗi giao diện từ <c>Resources/Strings*.resx</c>. XAML bind qua indexer (<see cref="LocExtension"/>);
/// đổi <see cref="Culture"/> phát PropertyChanged("Item[]") nên mọi chữ đổi ngay, không cần khởi động lại.
/// Chuỗi dựng sẵn trong ViewModel thì nghe <see cref="CultureChanged"/> để dựng lại.
/// </summary>
public sealed class LocalizationManager : INotifyPropertyChanged
{
    public static LocalizationManager Instance { get; } = new();

    /// <summary>Ngôn ngữ hỗ trợ: mã culture.</summary>
    public static IReadOnlyList<string> SupportedLanguages { get; } = ["en", "vi"];

    private readonly ResourceManager _resources = new("TqkRequestLab.Wpf.Resources.Strings", typeof(LocalizationManager).Assembly);
    private CultureInfo _culture = CultureInfo.GetCultureInfo("en");

    private LocalizationManager()
    {
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event Action? CultureChanged;

    public CultureInfo Culture
    {
        get => _culture;
        set
        {
            if (Equals(_culture, value)) return;
            _culture = value;
            CultureInfo.CurrentUICulture = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Culture)));
            CultureChanged?.Invoke();
        }
    }

    /// <summary>Thiếu khoá thì trả <c>[key]</c> để dễ thấy trên giao diện.</summary>
    public string this[string key] => _resources.GetString(key, _culture) ?? $"[{key}]";

    public string Format(string key, params object?[] args) => string.Format(_culture, this[key], args);
}
