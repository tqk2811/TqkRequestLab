using TqkRequestLab.Wpf.Settings.Enums;

namespace TqkRequestLab.Wpf.Settings.Models;

/// <summary>Cài đặt của người dùng, lưu ngoài workspace.</summary>
public class UserSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>Mã ngôn ngữ (<c>en</c>, <c>vi</c>).</summary>
    public string Language { get; set; } = "en";

    /// <summary>Workspace mở gần nhất, tự mở lại khi khởi động.</summary>
    public string? LastWorkspace { get; set; }
}
