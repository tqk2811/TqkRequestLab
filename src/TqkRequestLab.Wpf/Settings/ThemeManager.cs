using System.Windows;
using Microsoft.Win32;
using TqkRequestLab.Wpf.Settings.Enums;

namespace TqkRequestLab.Wpf.Settings;

/// <summary>
/// Đổi bảng màu bằng cách thay ResourceDictionary đầu tiên của <see cref="Application.Resources"/>;
/// mọi style dùng <c>DynamicResource</c> nên đổi là thấy ngay. Chế độ <see cref="AppTheme.System"/> đọc
/// <c>AppsUseLightTheme</c> trong registry và tự áp lại khi Windows đổi theme.
/// </summary>
public sealed class ThemeManager : IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private readonly Application _app;
    private AppTheme _theme = AppTheme.System;

    public ThemeManager(Application app)
    {
        _app = app;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public AppTheme Theme
    {
        get => _theme;
        set
        {
            _theme = value;
            Apply();
        }
    }

    public void Apply()
    {
        bool dark = _theme == AppTheme.Dark || (_theme == AppTheme.System && !IsSystemLight());
        ResourceDictionary palette = new()
        {
            Source = new Uri($"pack://application:,,,/Themes/{(dark ? "Dark" : "Light")}.xaml", UriKind.Absolute),
        };
        var merged = _app.Resources.MergedDictionaries;
        if (merged.Count > 0) merged[0] = palette;
        else merged.Add(palette);
    }

    private static bool IsSystemLight()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_theme == AppTheme.System && e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
            _app.Dispatcher.BeginInvoke(Apply);
    }

    /// <summary>Phải gỡ handler của <see cref="SystemEvents"/> (static) để không giữ đối tượng sống.</summary>
    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
}
