using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Wpf.Localization;
using TqkRequestLab.Wpf.Settings;
using TqkRequestLab.Wpf.Settings.Enums;
using TqkRequestLab.Wpf.Settings.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Chọn theme và ngôn ngữ: áp ngay và lưu vào settings.json. Không sở hữu <see cref="ThemeManager"/>.</summary>
public partial class SettingsViewModel : ObservableObject
{
    private readonly UserSettingsStore _store;
    private readonly UserSettings _settings;
    private readonly ThemeManager _themes;

    public SettingsViewModel(UserSettingsStore store, UserSettings settings, ThemeManager themes)
    {
        _store = store;
        _settings = settings;
        _themes = themes;
        Themes = Enum.GetValues<AppTheme>().Select(t => new OptionItem<AppTheme>(t, "Theme." + t)).ToList();
        Languages = [new OptionItem<string>("en", "Language.en"), new OptionItem<string>("vi", "Language.vi")];
        _selectedTheme = Themes.First(t => t.Value == settings.Theme);
        _selectedLanguage = Languages.FirstOrDefault(l => l.Value == settings.Language) ?? Languages[0];
        _copyCurlIncludeSecrets = settings.CopyCurlIncludeSecrets;
    }

    public IReadOnlyList<OptionItem<AppTheme>> Themes { get; }

    public IReadOnlyList<OptionItem<string>> Languages { get; }

    [ObservableProperty] private OptionItem<AppTheme> _selectedTheme;
    [ObservableProperty] private OptionItem<string> _selectedLanguage;
    [ObservableProperty] private bool _copyCurlIncludeSecrets;

    partial void OnCopyCurlIncludeSecretsChanged(bool value)
    {
        _settings.CopyCurlIncludeSecrets = value;
        _store.Save(_settings);
    }

    partial void OnSelectedThemeChanged(OptionItem<AppTheme> value)
    {
        _themes.Theme = value.Value;
        _settings.Theme = value.Value;
        _store.Save(_settings);
    }

    partial void OnSelectedLanguageChanged(OptionItem<string> value)
    {
        LocalizationManager.Instance.Culture = CultureInfo.GetCultureInfo(value.Value);
        _settings.Language = value.Value;
        _store.Save(_settings);
    }

    /// <summary>Cài đặt đang dùng (cho các ViewModel khác đọc/sửa rồi gọi <see cref="SaveSettings"/>).</summary>
    internal UserSettings Values => _settings;

    internal void SaveSettings() => _store.Save(_settings);

    public void SetLastWorkspace(string path)
    {
        _settings.LastWorkspace = path;
        _store.Save(_settings);
    }
}
