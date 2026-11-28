using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.Wpf.Settings.Models;

/// <summary>Cài đặt MCP server nhúng (lưu trong settings.json của người dùng, ngoài workspace).</summary>
public class McpServerSettings
{
    /// <summary>Mặc định tắt: chỉ bật khi người dùng chủ động.</summary>
    public bool Enabled { get; set; }

    public int Port { get; set; } = McpHostOptions.DefaultPort;

    /// <summary>Bearer token; null thì sinh ngẫu nhiên lần đầu cần dùng và lưu lại.</summary>
    public string? Token { get; set; }

    /// <summary>Hỏi người dùng trước khi AI sửa workspace/nhập/commit.</summary>
    public bool AskBeforeChanges { get; set; } = true;
}
