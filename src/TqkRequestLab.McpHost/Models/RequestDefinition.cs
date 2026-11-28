namespace TqkRequestLab.McpHost.Models;

/// <summary>Định nghĩa đầy đủ của một request, ở đúng định dạng YAML của file request.</summary>
public sealed class RequestDefinition
{
    public required string Path { get; init; }

    public required string Kind { get; init; }

    public required string Name { get; init; }

    public required string Yaml { get; init; }

    /// <summary>Request đang mở trong editor và có sửa chưa lưu (YAML phản ánh bản đang sửa).</summary>
    public bool HasUnsavedChanges { get; init; }
}
