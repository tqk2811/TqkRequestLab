using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using TqkRequestLab.McpHost.Enums;
using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost.Tools;

/// <summary>Tool sửa workspace: request, folder, environment, biến. Hỏi người dùng trước khi làm nếu app bật "Hỏi trước khi AI thay đổi".</summary>
[McpServerToolType]
public sealed class EditTools
{
    private const string YamlHelp = "YAML in the request file format (see get_request), e.g. \"kind: http\\nname: Get user\\nmethod: GET\\nurl: '{{baseUrl}}/users/1'\\nheaders:\\n  Accept: application/json\\n\". Kinds: http, graphql, grpc, mcp, websocket, sse.";

    private readonly IWorkspaceController _controller;
    private readonly ToolRunner _runner;

    public EditTools(IWorkspaceController controller, ToolRunner runner)
    {
        _controller = controller;
        _runner = runner;
    }

    [McpServerTool(Name = "create_request", Destructive = false)]
    [Description("Create a new request in a folder. Give either 'yaml' (full definition) or 'kind' + 'name' for an empty request. The file name is derived from the name. Created at the root, gRPC/MCP requests go to the 'grpc'/'mcp' folder. Returns the new request path.")]
    public Task<string> CreateRequest(
        [Description("Target folder path; omit for the root.")] string? folder_path = null,
        [Description("Request name; overrides the name inside 'yaml'.")] string? name = null,
        [Description("Request kind when no YAML is given: http, graphql, grpc, mcp, websocket or sse (default http).")] string? kind = null,
        [Description(YamlHelp)] string? yaml = null,
        CancellationToken cancellationToken = default)
    {
        string content = string.IsNullOrWhiteSpace(yaml)
            ? $"kind: {JsonSerializer.Serialize(string.IsNullOrWhiteSpace(kind) ? "http" : kind.Trim())}\nname: {JsonSerializer.Serialize(name ?? string.Empty)}\n"
            : yaml;
        return _runner.RunChangeAsync(new ChangeRequest(ChangeKind.CreateRequest, string.IsNullOrWhiteSpace(folder_path) ? "requests" : folder_path, name),
            async () => new { path = await _controller.CreateRequestAsync(folder_path, content, name, cancellationToken) }, cancellationToken);
    }

    [McpServerTool(Name = "update_request", Destructive = true, Idempotent = true)]
    [Description("Replace the whole definition of an existing request with the given YAML (read it first with get_request and send back the edited YAML). The kind cannot change. If the user is editing the same request with unsaved changes, the app asks the user which version to keep.")]
    public Task<string> UpdateRequest(
        [Description("Request path.")] string path,
        [Description(YamlHelp)] string yaml,
        CancellationToken cancellationToken = default)
        => _runner.RunAsync(async () =>
        {
            // Hộp thoại xác nhận hiện các dòng YAML thay đổi so với bản hiện tại.
            RequestDefinition current = await _controller.GetRequestAsync(path, cancellationToken);
            return await _runner.ApproveThenRunAsync(new ChangeRequest(ChangeKind.UpdateRequest, path, ChangeSummary.YamlDiff(current.Yaml, yaml)),
                async () => { await _controller.UpdateRequestAsync(path, yaml, cancellationToken); return new { path }; }, cancellationToken);
        });

    [McpServerTool(Name = "delete_request", Destructive = true)]
    [Description("Delete a request file.")]
    public Task<string> DeleteRequest([Description("Request path.")] string path, CancellationToken cancellationToken = default)
        => _runner.RunChangeAsync(new ChangeRequest(ChangeKind.DeleteRequest, path),
            async () => { await _controller.DeleteRequestAsync(path, cancellationToken); return new { deleted = path }; }, cancellationToken);

    [McpServerTool(Name = "create_folder", Destructive = false)]
    [Description("Create a sub-folder. Returns the new folder path.")]
    public Task<string> CreateFolder(
        [Description("Display name of the new folder.")] string name,
        [Description("Parent folder path; omit for the root.")] string? parent_path = null,
        CancellationToken cancellationToken = default)
        => _runner.RunChangeAsync(new ChangeRequest(ChangeKind.CreateFolder, string.IsNullOrWhiteSpace(parent_path) ? "requests" : parent_path, name),
            async () => new { path = await _controller.CreateFolderAsync(parent_path, name, cancellationToken) }, cancellationToken);

    [McpServerTool(Name = "rename_folder", Destructive = false, Idempotent = true)]
    [Description("Change the display name of a folder (stored in its _folder.yaml; the directory on disk and request paths stay the same).")]
    public Task<string> RenameFolder(
        [Description("Folder path.")] string path,
        [Description("New display name.")] string new_name,
        CancellationToken cancellationToken = default)
        => _runner.RunChangeAsync(new ChangeRequest(ChangeKind.RenameFolder, path, new_name),
            async () => { await _controller.RenameFolderAsync(path, new_name, cancellationToken); return new { path, name = new_name }; }, cancellationToken);

    [McpServerTool(Name = "delete_folder", Destructive = true)]
    [Description("Delete a folder with every request and sub-folder inside it. The root folder cannot be deleted.")]
    public Task<string> DeleteFolder([Description("Folder path.")] string path, CancellationToken cancellationToken = default)
        => _runner.RunChangeAsync(new ChangeRequest(ChangeKind.DeleteFolder, path),
            async () => { await _controller.DeleteFolderAsync(path, cancellationToken); return new { deleted = path }; }, cancellationToken);

    [McpServerTool(Name = "upsert_environment", Destructive = false, Idempotent = true)]
    [Description("Create an environment or update its variables. Keys in 'variables'/'secrets' are added or overwritten, a null value removes the key, keys not mentioned stay unchanged. Secrets are stored in .secrets.local.yaml (ignored by git) instead of the environment file.")]
    public Task<string> UpsertEnvironment(
        [Description("Environment name (created when it does not exist).")] string name,
        [Description("Variables to set; null value removes the variable.")] Dictionary<string, string?>? variables = null,
        [Description("Secret variables to set; null value removes the secret.")] Dictionary<string, string?>? secrets = null,
        [Description("New name for the environment.")] string? rename_to = null,
        CancellationToken cancellationToken = default)
        => _runner.RunChangeAsync(new ChangeRequest(ChangeKind.UpsertEnvironment, name, DescribeKeys(variables, secrets, rename_to)),
            async () =>
            {
                await _controller.UpsertEnvironmentAsync(new EnvironmentUpdate
                {
                    Name = name,
                    RenameTo = rename_to,
                    Changes = new VariablesUpdate { Variables = variables, Secrets = secrets },
                }, cancellationToken);
                return new { environment = rename_to ?? name };
            }, cancellationToken);

    [McpServerTool(Name = "delete_environment", Destructive = true)]
    [Description("Delete an environment and its secrets.")]
    public Task<string> DeleteEnvironment([Description("Environment name.")] string name, CancellationToken cancellationToken = default)
        => _runner.RunChangeAsync(new ChangeRequest(ChangeKind.DeleteEnvironment, name),
            async () => { await _controller.DeleteEnvironmentAsync(name, cancellationToken); return new { deleted = name }; }, cancellationToken);

    [McpServerTool(Name = "update_workspace_variables", Destructive = false, Idempotent = true)]
    [Description("Update workspace-level variables (used by every environment). Same merge rules as upsert_environment.")]
    public Task<string> UpdateWorkspaceVariables(
        [Description("Variables to set; null value removes the variable.")] Dictionary<string, string?>? variables = null,
        [Description("Secret variables to set; null value removes the secret.")] Dictionary<string, string?>? secrets = null,
        CancellationToken cancellationToken = default)
        => _runner.RunChangeAsync(new ChangeRequest(ChangeKind.UpdateWorkspaceVariables, "workspace", DescribeKeys(variables, secrets, null)),
            async () =>
            {
                await _controller.UpdateWorkspaceVariablesAsync(new VariablesUpdate { Variables = variables, Secrets = secrets }, cancellationToken);
                return new { updated = true };
            }, cancellationToken);

    /// <summary>Tên biến (không kèm giá trị, để không hiện secret trong hộp thoại xác nhận).</summary>
    private static string? DescribeKeys(Dictionary<string, string?>? variables, Dictionary<string, string?>? secrets, string? renameTo)
    {
        List<string> parts = new();
        if (renameTo is not null) parts.Add("→ " + renameTo);
        if (variables is { Count: > 0 }) parts.Add(string.Join(", ", variables.Keys));
        if (secrets is { Count: > 0 }) parts.Add("secrets: " + string.Join(", ", secrets.Keys));
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }
}
