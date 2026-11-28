using System.ComponentModel;
using ModelContextProtocol.Server;
using TqkRequestLab.McpHost.Interfaces;

namespace TqkRequestLab.McpHost.Tools;

/// <summary>Tool gửi request và chạy folder (pre-request script, OAuth2, test như nút Send/Run). Không hỏi người dùng.</summary>
[McpServerToolType]
public sealed class SendTools
{
    private readonly IWorkspaceController _controller;
    private readonly ToolRunner _runner;

    public SendTools(IWorkspaceController controller, ToolRunner runner)
    {
        _controller = controller;
        _runner = runner;
    }

    [McpServerTool(Name = "send_request", OpenWorld = true)]
    [Description("Send one saved request through the app pipeline (variables, pre-request script, OAuth2, test script) and return status, headers, body (truncated when large), stream messages and test results. Unsaved edits of the request open in the editor are saved first. WebSocket requests need an interactive connection and cannot be sent this way.")]
    public Task<string> SendRequest(
        [Description("Request path, e.g. 'requests/users/get-user.req.yaml'.")] string path,
        [Description("Environment name; omit to use the environment selected in the app, empty string for no environment.")] string? environment = null,
        [Description("Maximum body characters to return (default 20000).")] int max_body_chars = RunResultMapper.DefaultMaxBodyChars,
        CancellationToken cancellationToken = default)
        => _runner.RunAsync(async () => new RunResultMapper(max_body_chars).ToResponse(await _controller.SendRequestAsync(path, environment, cancellationToken)));

    [McpServerTool(Name = "run_folder", OpenWorld = true)]
    [Description("Run every request of a folder (recursively, in tree order) like the Run folder window, and return a summary with pass/fail and test results per request.")]
    public Task<string> RunFolder(
        [Description("Folder path; omit for the whole workspace.")] string? folder_path = null,
        [Description("Environment name; omit to use the environment selected in the app, empty string for no environment.")] string? environment = null,
        [Description("Stop at the first failed request.")] bool stop_on_failure = false,
        CancellationToken cancellationToken = default)
        => _runner.RunAsync(async () => RunResultMapper.ToSummary(await _controller.RunFolderAsync(folder_path, environment, stop_on_failure, cancellationToken)));
}
