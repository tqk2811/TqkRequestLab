using System.ComponentModel;
using ModelContextProtocol.Server;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.McpHost.Interfaces;

namespace TqkRequestLab.McpHost.Tools;

/// <summary>Tool chỉ đọc: thông tin workspace, cây request, định nghĩa request, environment, response gần nhất. Không bao giờ hỏi người dùng.</summary>
[McpServerToolType]
public sealed class WorkspaceReadTools
{
    private readonly IWorkspaceController _controller;
    private readonly ToolRunner _runner;

    public WorkspaceReadTools(IWorkspaceController controller, ToolRunner runner)
    {
        _controller = controller;
        _runner = runner;
    }

    [McpServerTool(Name = "get_workspace_info", ReadOnly = true, Idempotent = true)]
    [Description("Get the workspace open in TqkRequestLab: root path, name, request count, environments, the selected environment and the request open in the editor. Paths used by every other tool are relative to the workspace root with '/' separators (e.g. 'requests/users/get-user.req.yaml').")]
    public Task<string> GetWorkspaceInfo(CancellationToken cancellationToken)
        => _runner.RunAsync(() => _controller.GetWorkspaceInfoAsync(cancellationToken));

    [McpServerTool(Name = "list_tree", ReadOnly = true, Idempotent = true)]
    [Description("List folders and requests as a tree. Folder nodes have 'children'; request nodes have kind (http, graphql, grpc, mcp, websocket, sse), method and url. The root folder is 'requests'; gRPC and MCP requests usually live in 'grpc' and 'mcp'.")]
    public Task<string> ListTree(
        [Description("Folder to list (e.g. 'requests/users'); omit for the whole workspace.")] string? folder_path = null,
        [Description("How many levels of sub-folders to expand; omit for all.")] int? max_depth = null,
        CancellationToken cancellationToken = default)
        => _runner.RunAsync(() => _controller.GetTreeAsync(folder_path, max_depth, cancellationToken));

    [McpServerTool(Name = "get_request", ReadOnly = true, Idempotent = true)]
    [Description("Get the full definition of a request as YAML, in exactly the format of the request file on disk (the same YAML is accepted by create_request/update_request). If the request is open in the editor with unsaved edits, the YAML reflects those edits.")]
    public Task<string> GetRequest(
        [Description("Request path, e.g. 'requests/users/get-user.req.yaml'.")] string path,
        CancellationToken cancellationToken = default)
        => _runner.RunAsync(() => _controller.GetRequestAsync(path, cancellationToken));

    [McpServerTool(Name = "list_environments", ReadOnly = true, Idempotent = true)]
    [Description("List workspace-level variables and every environment with its variables. Secret variables (stored in .secrets.local.yaml, outside git) are listed by name only; their values are never returned.")]
    public Task<string> ListEnvironments(CancellationToken cancellationToken)
        => _runner.RunAsync(() => _controller.GetEnvironmentsAsync(cancellationToken));

    [McpServerTool(Name = "get_last_response", ReadOnly = true, Idempotent = true)]
    [Description("Get the last response of a request sent in this app session (by the user or by send_request): status, headers, body (truncated when large), script errors and test results. Returns null when it has not been sent yet.")]
    public Task<string> GetLastResponse(
        [Description("Request path.")] string path,
        [Description("Maximum body characters to return (default 20000).")] int max_body_chars = RunResultMapper.DefaultMaxBodyChars,
        CancellationToken cancellationToken = default)
        => _runner.RunAsync(async () =>
        {
            RequestRunResult? run = await _controller.GetLastResultAsync(path, cancellationToken);
            return run is null ? null : new RunResultMapper(max_body_chars).ToResponse(run);
        });
}
