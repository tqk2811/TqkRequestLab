using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Mục trong ComboBox environment; <see cref="Settings"/> null nghĩa là không dùng environment.</summary>
public record EnvironmentOption(string DisplayName, EnvironmentSettings? Settings);
