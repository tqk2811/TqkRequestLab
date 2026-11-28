using System.ComponentModel;
using ModelContextProtocol.Server;
using TqkRequestLab.Importers;
using TqkRequestLab.McpHost.Enums;
using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost.Tools;

/// <summary>Tool nhập nội dung từ định dạng khác vào workspace (dùng importer của app).</summary>
[McpServerToolType]
public sealed class ImportTools
{
    private readonly IWorkspaceController _controller;
    private readonly ToolRunner _runner;
    private readonly ImportFormatRegistry _formats = new();

    public ImportTools(IWorkspaceController controller, ToolRunner runner)
    {
        _controller = controller;
        _runner = runner;
    }

    [McpServerTool(Name = "import_content", Destructive = false)]
    [Description("Import content into a folder; the format is detected automatically: cURL command, OpenAPI/Swagger (JSON or YAML), Postman collection, Insomnia export, HAR, or .http/.rest file. A cURL command becomes one request in the folder; other formats create a new sub-folder named after the collection. Secrets found in the content are moved to .secrets.local.yaml.")]
    public Task<string> ImportContent(
        [Description("The text to import.")] string content,
        [Description("Target folder path; omit for the root.")] string? folder_path = null,
        [Description("Name used when the content has no collection name (e.g. the original file name without extension).")] string? source_name = null,
        CancellationToken cancellationToken = default)
        => _runner.RunAsync(() =>
            // Đọc thử trước để hộp thoại xác nhận hiện định dạng và số request; nội dung hỏng thì báo lỗi luôn, không hỏi.
            _runner.ApproveThenRunAsync(
                new ChangeRequest(ChangeKind.Import, string.IsNullOrWhiteSpace(folder_path) ? "requests" : folder_path, ChangeSummary.Import(_formats, content, source_name)),
                () => _controller.ImportAsync(folder_path, content, source_name, cancellationToken), cancellationToken));
}
