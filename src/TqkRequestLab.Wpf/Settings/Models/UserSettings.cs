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

    /// <summary>Copy as cURL có thay giá trị thật của biến secret không; mặc định giữ <c>{{tên}}</c> để không lộ ra clipboard.</summary>
    public bool CopyCurlIncludeSecrets { get; set; }

    /// <summary>MCP server nhúng cho AI điều khiển app.</summary>
    public McpServerSettings Mcp { get; set; } = new();
}
