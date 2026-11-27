namespace TqkRequestLab.Core.Models;

/// <summary>Nội dung <c>workspace.yaml</c>.</summary>
public class WorkspaceSettings
{
    public const int CurrentFormatVersion = 1;

    public required string Name { get; set; }

    /// <summary>Phiên bản định dạng để migrate về sau.</summary>
    public int FormatVersion { get; set; } = CurrentFormatVersion;

    /// <summary>Biến cấp workspace, ưu tiên thấp nhất (trước secret).</summary>
    public Dictionary<string, string> Variables { get; set; } = new();
}
