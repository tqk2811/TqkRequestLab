using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Mục trong ComboBox environment; <see cref="Settings"/> null nghĩa là không dùng environment (nhãn theo ngôn ngữ).</summary>
public class EnvironmentOption : ObservableObject
{
    public EnvironmentOption(EnvironmentSettings? settings)
    {
        Settings = settings;
        if (settings is null)
            LocalizationManager.Instance.CultureChanged += () => OnPropertyChanged(nameof(DisplayName));
    }

    public EnvironmentSettings? Settings { get; }

    public string DisplayName => Settings?.Name ?? LocalizationManager.Instance["App.NoEnvironment"];

    public override string ToString() => DisplayName;
}
