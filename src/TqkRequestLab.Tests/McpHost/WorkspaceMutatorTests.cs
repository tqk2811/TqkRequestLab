using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.McpHost;
using TqkRequestLab.McpHost.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.McpHost;

/// <summary>Thao tác sửa workspace của AI trên workspace thật trong thư mục tạm.</summary>
public class WorkspaceMutatorTests
{
    private static (WorkspaceStore Store, Workspace Workspace) Open(TempDirectory dir)
    {
        WorkspaceStore store = new(dir.Path);
        store.Initialize("Test");
        return (store, store.Load());
    }

    private static WorkspaceMutator Mutator(TempDirectory dir)
    {
        (WorkspaceStore store, Workspace workspace) = Open(dir);
        return new WorkspaceMutator(store, workspace);
    }

    [Fact]
    public void CreateUpdateDeleteRequest_RoundTripsYaml()
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);

        string created = mutator.CreateRequest(null, "kind: http\nname: Get user\nmethod: post\nurl: http://x/users\nheaders:\n  Accept: application/json\n", null);
        string relative = mutator.Paths.ToRelative(created);
        Assert.Equal("requests/get-user.req.yaml", relative);

        (WorkspaceStore store, Workspace reloaded) = Open(dir);
        HttpRequestItem http = Assert.IsType<HttpRequestItem>(Assert.Single(reloaded.EnumerateRequests()).Request);
        Assert.Equal("POST", http.Method);
        Assert.Equal("application/json", http.Headers["Accept"]);
        int order = http.Order;

        WorkspaceMutator again = new(store, reloaded);
        again.UpdateRequest(relative, "kind: http\nname: Get user\nmethod: GET\nurl: http://x/users/1\n");
        HttpRequestItem updated = Assert.IsType<HttpRequestItem>(Assert.Single(store.Load().EnumerateRequests()).Request);
        Assert.Equal("http://x/users/1", updated.Url);
        Assert.Equal(order, updated.Order); // YAML không có order: giữ thứ tự cũ

        again.DeleteRequest(relative);
        Assert.Empty(store.Load().EnumerateRequests());
    }

    [Fact]
    public void CreateRequest_KindOnly_GrpcGoesToGrpcFolder()
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);

        string created = mutator.CreateRequest("", "kind: grpc\nname: \"\"\n", "Say hello");

        Assert.Equal("grpc/say-hello.grpc.yaml", mutator.Paths.ToRelative(created));
    }

    [Fact]
    public void UpdateRequest_KindChange_IsRejected()
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);
        string path = mutator.Paths.ToRelative(mutator.CreateRequest(null, "kind: http\nname: A\n", null));

        Assert.Throws<WorkspaceOperationException>(() => mutator.UpdateRequest(path, "kind: sse\nname: A\n"));
    }

    [Fact]
    public void InvalidYaml_AndUnknownKind_GiveClearErrors()
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);

        Assert.Contains("YAML", Assert.Throws<WorkspaceOperationException>(() => mutator.CreateRequest(null, "kind: [http", null)).Message);
        Assert.Contains("ftp", Assert.Throws<WorkspaceOperationException>(() => mutator.CreateRequest(null, "kind: ftp\nname: A\n", null)).Message);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("requests/../../outside")]
    public void PathOutsideWorkspace_IsRejected(string path)
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);

        WorkspaceOperationException ex = Assert.Throws<WorkspaceOperationException>(() => mutator.CreateFolder(path, "x"));
        Assert.Contains("outside", ex.Message);
    }

    [Fact]
    public void Folders_CreateRenameDelete()
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);

        string folder = mutator.Paths.ToRelative(mutator.CreateFolder("requests", "Users API"));
        Assert.Equal("requests/users-api", folder);
        string request = mutator.CreateRequest(folder, "kind: http\nname: List\n", null);

        mutator.RenameFolder(folder, "Users");
        (WorkspaceStore store, Workspace reloaded) = Open(dir);
        Assert.Equal("Users", Assert.Single(reloaded.Requests.Folders).DisplayName);

        IReadOnlyList<string> removed = new WorkspaceMutator(store, reloaded).DeleteFolder(folder);
        Assert.Equal([request], removed);
        Assert.False(Directory.Exists(dir.Combine("requests", "users-api")));
        Assert.Throws<WorkspaceOperationException>(() => mutator.DeleteFolder("requests"));
    }

    [Fact]
    public void UpsertEnvironment_MergesVariables_SecretsGoToSecretsFile_AndRename()
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);

        mutator.UpsertEnvironment(new EnvironmentUpdate
        {
            Name = "dev",
            Changes = new VariablesUpdate
            {
                Variables = new Dictionary<string, string?> { ["baseUrl"] = "http://dev", ["old"] = "1" },
                Secrets = new Dictionary<string, string?> { ["token"] = "s3cret" },
            },
        });
        (WorkspaceStore store, Workspace ws) = Open(dir);
        new WorkspaceMutator(store, ws).UpsertEnvironment(new EnvironmentUpdate
        {
            Name = "DEV",
            RenameTo = "staging",
            Changes = new VariablesUpdate { Variables = new Dictionary<string, string?> { ["old"] = null, ["extra"] = "2" } },
        });

        Workspace final = store.Load();
        EnvironmentSettings env = Assert.Single(final.Environments);
        Assert.Equal("staging", env.Name);
        Assert.Equal(new Dictionary<string, string> { ["baseUrl"] = "http://dev", ["extra"] = "2" }, env.Variables);
        Assert.Equal("s3cret", final.Secrets.Environments["staging"]["token"]);
        Assert.DoesNotContain("s3cret", File.ReadAllText(env.FilePath!));

        new WorkspaceMutator(store, final).DeleteEnvironment("staging");
        Assert.Empty(store.Load().Environments);
    }

    [Fact]
    public void UpdateWorkspaceVariables_AndSnapshotHidesSecretValues()
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);

        mutator.UpdateWorkspaceVariables(new VariablesUpdate
        {
            Variables = new Dictionary<string, string?> { ["host"] = "x" },
            Secrets = new Dictionary<string, string?> { ["apiKey"] = "k-123" },
        });

        Workspace ws = new WorkspaceStore(dir.Path).Load();
        EnvironmentListInfo info = new WorkspaceSnapshotBuilder(ws).BuildEnvironments(null);
        Assert.Equal("x", info.WorkspaceVariables["host"]);
        Assert.Equal(["apiKey"], info.WorkspaceSecretNames);
        Assert.DoesNotContain("k-123", ToolsJson(info));
    }

    [Fact]
    public void Import_Curl_CreatesRequestInFolder_UnknownFormatFails()
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);

        ImportInfo info = mutator.Import(new ImportFormatRegistry(), null, "curl -X POST https://api.example.com/users -H 'Accept: application/json'", null);

        Assert.Equal("curl", info.Format);
        Assert.Equal(1, info.RequestCount);
        Assert.StartsWith("requests/", info.CreatedPath);
        Assert.Throws<WorkspaceOperationException>(() => mutator.Import(new ImportFormatRegistry(), null, "hello world", null));
    }

    [Fact]
    public void SnapshotTree_UsesRelativePaths_AndDepthLimit()
    {
        using TempDirectory dir = new();
        WorkspaceMutator mutator = Mutator(dir);
        string folder = mutator.Paths.ToRelative(mutator.CreateFolder(null, "A"));
        mutator.CreateRequest(folder, "kind: http\nname: R\nurl: http://x\n", null);
        Workspace ws = new WorkspaceStore(dir.Path).Load();
        WorkspaceSnapshotBuilder builder = new(ws);

        TreeNodeInfo full = builder.BuildTree(ws.Requests, null);
        TreeNodeInfo a = Assert.Single(full.Children!);
        TreeNodeInfo r = Assert.Single(a.Children!);
        Assert.Equal("requests/a/r.req.yaml", r.Path);
        Assert.Equal("http", r.Kind);
        Assert.Equal("GET", r.Method);

        TreeNodeInfo shallow = builder.BuildTree(ws.Requests, 0);
        Assert.Null(Assert.Single(shallow.Children!).Children);
    }

    private static string ToolsJson<T>(T value) => TqkRequestLab.McpHost.Tools.ToolRunner.ToJson(value);
}
