using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.Core.Models;
using TqkRequestLab.McpHost;
using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.Tests.McpHost;

/// <summary>Controller giả: trả dữ liệu cố định và ghi lại các lời gọi thay đổi.</summary>
internal sealed class FakeWorkspaceController : IWorkspaceController
{
    public List<string> Calls { get; } = new();

    public RequestRunResult? LastResult { get; set; }

    public Task<WorkspaceInfo> GetWorkspaceInfoAsync(CancellationToken cancellationToken) => Task.FromResult(new WorkspaceInfo
    {
        RootPath = @"C:\ws",
        Name = "Fake workspace",
        RequestCount = 1,
        Environments = ["dev"],
        SelectedEnvironment = "dev",
        LoadErrors = [],
    });

    public Task<TreeNodeInfo> GetTreeAsync(string? folderPath, int? maxDepth, CancellationToken cancellationToken) => Task.FromResult(new TreeNodeInfo
    {
        Type = "folder",
        Path = "requests",
        Name = "Fake workspace",
        Children = [new TreeNodeInfo { Type = "request", Path = "requests/a.req.yaml", Name = "A", Kind = "http", Method = "GET", Url = "http://x" }],
    });

    public Task<RequestDefinition> GetRequestAsync(string path, CancellationToken cancellationToken)
        => path == "requests/a.req.yaml"
            ? Task.FromResult(new RequestDefinition { Path = path, Kind = "http", Name = "A", Yaml = "kind: http\nname: A\n" })
            : throw new WorkspaceOperationException($"Request '{path}' not found.");

    public Task<EnvironmentListInfo> GetEnvironmentsAsync(CancellationToken cancellationToken) => Task.FromResult(new EnvironmentListInfo
    {
        WorkspaceVariables = new Dictionary<string, string> { ["baseUrl"] = "http://x" },
        WorkspaceSecretNames = ["apiKey"],
        Environments = [],
    });

    public Task<RequestRunResult?> GetLastResultAsync(string path, CancellationToken cancellationToken) => Task.FromResult(LastResult);

    public Task<RequestRunResult> SendRequestAsync(string path, string? environment, CancellationToken cancellationToken)
    {
        Calls.Add($"send {path} {environment}");
        return Task.FromResult(LastResult ?? new RequestRunResult { Result = new RequestResult { StatusCode = 200 } });
    }

    public Task<CollectionRunSummary> RunFolderAsync(string? folderPath, string? environment, bool stopOnFailure, CancellationToken cancellationToken)
        => Task.FromResult(new CollectionRunSummary { Name = "requests", Items = [] });

    public Task<string> CreateRequestAsync(string? folderPath, string yaml, string? name, CancellationToken cancellationToken)
    {
        Calls.Add($"create {folderPath} {name} {yaml}");
        return Task.FromResult("requests/new.req.yaml");
    }

    public Task UpdateRequestAsync(string path, string yaml, CancellationToken cancellationToken) => Record($"update {path}");

    public Task DeleteRequestAsync(string path, CancellationToken cancellationToken) => Record($"delete {path}");

    public Task<string> CreateFolderAsync(string? parentPath, string name, CancellationToken cancellationToken)
    {
        Calls.Add($"mkdir {parentPath} {name}");
        return Task.FromResult("requests/" + name);
    }

    public Task RenameFolderAsync(string path, string newName, CancellationToken cancellationToken) => Record($"rename {path} {newName}");

    public Task DeleteFolderAsync(string path, CancellationToken cancellationToken) => Record($"rmdir {path}");

    public Task UpsertEnvironmentAsync(EnvironmentUpdate update, CancellationToken cancellationToken) => Record($"env {update.Name}");

    public Task DeleteEnvironmentAsync(string name, CancellationToken cancellationToken) => Record($"delenv {name}");

    public Task UpdateWorkspaceVariablesAsync(VariablesUpdate update, CancellationToken cancellationToken) => Record("wsvars");

    public Task<ImportInfo> ImportAsync(string? folderPath, string content, string? sourceName, CancellationToken cancellationToken)
    {
        Calls.Add($"import {folderPath}");
        return Task.FromResult(new ImportInfo { Format = "curl", RequestCount = 1, MovedSecrets = [], Warnings = [] });
    }

    public Task<GitStatusInfo> GetGitStatusAsync(CancellationToken cancellationToken)
        => Task.FromResult(new GitStatusInfo { Branch = "main", Changes = [new GitChangeInfo("requests/a.req.yaml", "modified")] });

    public Task<string> GetGitDiffAsync(string? path, CancellationToken cancellationToken) => Task.FromResult(new string('x', 50));

    public Task<IReadOnlyList<string>> GetGitCommitFilesAsync(IReadOnlyList<string>? paths, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<string>>(paths is { Count: > 0 } ? paths.ToList() : ["requests/a.req.yaml"]);

    public Task<string> GitCommitAsync(string message, IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        Calls.Add($"commit {message} {string.Join(",", files)}");
        return Task.FromResult("abc123");
    }

    private Task Record(string call)
    {
        Calls.Add(call);
        return Task.CompletedTask;
    }
}
