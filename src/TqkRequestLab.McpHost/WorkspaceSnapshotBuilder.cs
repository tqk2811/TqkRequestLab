using TqkRequestLab.Core.Models;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost;

/// <summary>
/// Chụp trạng thái workspace thành model trả cho AI. Gọi trên thread đang sở hữu <see cref="Workspace"/> (UI thread của app):
/// kết quả là bản sao, đọc ở thread khác thoải mái. Giá trị secret không bao giờ được chép ra.
/// </summary>
public class WorkspaceSnapshotBuilder
{
    private readonly Workspace _workspace;
    private readonly WorkspacePathResolver _paths;

    public WorkspaceSnapshotBuilder(Workspace workspace)
    {
        _workspace = workspace;
        _paths = new WorkspacePathResolver(workspace);
    }

    public WorkspaceInfo BuildInfo(string? selectedEnvironment, string? openRequestFullPath, IReadOnlyList<string> loadErrors) => new()
    {
        RootPath = _workspace.RootPath,
        Name = _workspace.Settings.Name,
        RequestCount = _workspace.EnumerateRequests().Count(),
        Environments = _workspace.Environments.Select(e => e.Name).ToList(),
        SelectedEnvironment = selectedEnvironment,
        OpenRequest = openRequestFullPath is null ? null : _paths.ToRelative(openRequestFullPath),
        LoadErrors = loadErrors.ToList(),
    };

    /// <param name="maxDepth">Số tầng folder con được liệt kê; null = không giới hạn.</param>
    public TreeNodeInfo BuildTree(WorkspaceFolder folder, int? maxDepth)
    {
        bool expand = maxDepth is null || maxDepth >= 0;
        List<TreeNodeInfo>? children = null;
        if (expand)
        {
            children = new();
            foreach (WorkspaceFolder sub in folder.Folders) children.Add(BuildTree(sub, maxDepth - 1));
            foreach (WorkspaceRequest request in folder.Requests) children.Add(BuildRequest(request));
        }
        return new TreeNodeInfo
        {
            Type = "folder",
            Path = _paths.ToRelative(folder.DirectoryPath),
            Name = folder.Parent is null ? _workspace.Settings.Name : folder.DisplayName,
            Children = children,
        };
    }

    private TreeNodeInfo BuildRequest(WorkspaceRequest entry) => new()
    {
        Type = "request",
        Path = _paths.ToRelative(entry.FilePath),
        Name = entry.Request.Name,
        Kind = entry.Request.Kind,
        Method = entry.Request switch
        {
            HttpRequestItem h => h.Method,
            SseRequestItem s => s.Method,
            GrpcRequestItem g => g.Method,
            _ => null,
        },
        Url = entry.Request switch
        {
            HttpRequestItem h => h.Url,
            SseRequestItem s => s.Url,
            GrpcRequestItem g => g.Url,
            GraphQlRequestItem q => q.Url,
            WebSocketRequestItem w => w.Url,
            McpRequestItem m => string.IsNullOrEmpty(m.Url) ? null : m.Url,
            _ => null,
        },
    };

    public EnvironmentListInfo BuildEnvironments(string? selectedEnvironment) => new()
    {
        WorkspaceVariables = new Dictionary<string, string>(_workspace.Settings.Variables),
        WorkspaceSecretNames = _workspace.Secrets.Variables.Keys.ToList(),
        Environments = _workspace.Environments.Select(e => new EnvironmentInfo
        {
            Name = e.Name,
            Variables = new Dictionary<string, string>(e.Variables),
            SecretNames = _workspace.Secrets.Environments.TryGetValue(e.Name, out Dictionary<string, string>? secrets) ? secrets.Keys.ToList() : [],
        }).ToList(),
        SelectedEnvironment = selectedEnvironment,
    };
}
