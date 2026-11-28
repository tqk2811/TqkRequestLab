namespace TqkRequestLab.McpHost.Models;

/// <summary>Kết quả nhập nội dung vào workspace.</summary>
public sealed class ImportInfo
{
    public required string Format { get; init; }

    public required int RequestCount { get; init; }

    /// <summary>File request hoặc folder vừa tạo (tương đối workspace).</summary>
    public string? CreatedPath { get; init; }

    public required IReadOnlyList<string> MovedSecrets { get; init; }

    public required IReadOnlyList<string> Warnings { get; init; }
}
