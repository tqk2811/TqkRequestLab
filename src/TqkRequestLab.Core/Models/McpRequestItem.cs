using TqkRequestLab.Core.Enums;

namespace TqkRequestLab.Core.Models;

/// <summary>Request tới một MCP server: cách kết nối và một thao tác (liệt kê/gọi tool, đọc resource, lấy prompt).</summary>
public class McpRequestItem : RequestItem
{
    public const string KindName = "mcp";

    public override string Kind => KindName;

    public McpTransportType Transport { get; set; } = McpTransportType.Stdio;

    /// <summary>Lệnh chạy server (stdio).</summary>
    public string Command { get; set; } = string.Empty;

    /// <summary>Đối số dòng lệnh, mỗi phần tử một đối số (stdio).</summary>
    public List<string> Arguments { get; set; } = new();

    public string? WorkingDirectory { get; set; }

    /// <summary>Biến môi trường thêm cho tiến trình server (stdio).</summary>
    public Dictionary<string, string> EnvironmentVariables { get; set; } = new();

    /// <summary>Endpoint Streamable HTTP.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>Header gửi kèm (http).</summary>
    public Dictionary<string, string> Headers { get; set; } = new();

    public McpOperation Operation { get; set; } = McpOperation.ListTools;

    /// <summary>Tên tool/prompt hoặc URI resource, tuỳ <see cref="Operation"/>.</summary>
    public string Target { get; set; } = string.Empty;

    /// <summary>Đối số của tool/prompt dạng object JSON.</summary>
    public string ArgumentsJson { get; set; } = "{}";

    public override RequestItem Clone() => new McpRequestItem
    {
        Name = Name,
        Order = Order,
        Variables = new(Variables),
        Scripts = Scripts.Clone(),
        Transport = Transport,
        Command = Command,
        Arguments = new(Arguments),
        WorkingDirectory = WorkingDirectory,
        EnvironmentVariables = new(EnvironmentVariables),
        Url = Url,
        Headers = new(Headers),
        Operation = Operation,
        Target = Target,
        ArgumentsJson = ArgumentsJson,
    };
}
