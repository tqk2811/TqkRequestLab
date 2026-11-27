using TqkRequestLab.Core.Helpers;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage;
using TqkRequestLab.Storage.Models;

namespace TqkRequestLab.Tests.Storage;

public class EnvironmentEditTests
{
    [Fact]
    public void RenameEnvironment_MovesFileToNewSlug()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        EnvironmentSettings env = new() { Name = "dev", Variables = { ["a"] = "1" } };
        store.SaveEnvironment(env);
        string old = env.FilePath!;

        store.RenameEnvironment(env, "Staging EU");

        Assert.False(File.Exists(old));
        Assert.EndsWith("staging-eu.yaml", env.FilePath);
        EnvironmentSettings loaded = Assert.Single(store.Load().Environments);
        Assert.Equal("Staging EU", loaded.Name);
        Assert.Equal("1", loaded.Variables["a"]);
    }

    [Fact]
    public void RenameEnvironment_SameSlug_KeepsFile()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        EnvironmentSettings env = new() { Name = "dev" };
        store.SaveEnvironment(env);
        string old = env.FilePath!;

        store.RenameEnvironment(env, "Dev");

        Assert.Equal(old, env.FilePath);
        Assert.Equal("Dev", Assert.Single(store.Load().Environments).Name);
    }

    [Fact]
    public void DeleteEnvironment_RemovesFile()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        EnvironmentSettings env = new() { Name = "dev" };
        store.SaveEnvironment(env);

        store.DeleteEnvironment(env);

        Assert.Empty(store.Load().Environments);
    }

    [Fact]
    public void RenderRequest_MatchesSavedFile_WithoutTouchingIt()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        Workspace ws = store.Load();
        WorkspaceRequest r = store.CreateRequest(ws.Requests, new HttpRequestItem { Name = "a", Url = "https://x/1" });
        string onDisk = File.ReadAllText(r.FilePath);
        ((HttpRequestItem)r.Request).Url = "https://x/2";

        string rendered = store.RenderRequest(r);

        Assert.Contains("https://x/2", rendered);
        Assert.Equal(onDisk, File.ReadAllText(r.FilePath));
    }

    [Fact]
    public void LineDiff_MarksRemovedAndAddedLines()
    {
        string diff = LineDiff.Unified("a\nb\nc\n", "a\r\nB\r\nc\r\nd\r\n", "disk", "mine");

        Assert.Equal("--- disk\n+++ mine\n@@ -1,3 +1,4 @@\n a\n-b\n+B\n c\n+d\n", diff);
        Assert.Equal(string.Empty, LineDiff.Unified("x\r\n", "x\n", "a", "b"));
    }

    [Fact]
    public void Writer_ChainedRename_KeepsSecretsAndFileNames()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        store.SaveEnvironment(new EnvironmentSettings { Name = "A", Variables = { ["v"] = "a" } });
        store.SaveEnvironment(new EnvironmentSettings { Name = "B", Variables = { ["v"] = "b" } });
        store.SaveSecrets(new SecretSettings { Environments = { ["A"] = new() { ["s"] = "sa" }, ["B"] = new() { ["s"] = "sb" } } });
        Workspace ws = store.Load();
        EnvironmentSettings a = ws.Environments.Single(e => e.Name == "A"), b = ws.Environments.Single(e => e.Name == "B");

        // B -> C rồi A -> B (thứ tự trong danh sách: A trước B).
        new WorkspaceVariablesWriter(store).Write(ws, new(), new(),
        [
            new EnvironmentEdit { Existing = a, Name = "B", Variables = new() { ["v"] = "a" }, Secrets = new() { ["s"] = "sa" } },
            new EnvironmentEdit { Existing = b, Name = "C", Variables = new() { ["v"] = "b" }, Secrets = new() { ["s"] = "sb" } },
        ], [], []);

        Workspace loaded = store.Load();
        Assert.Equal(["B", "C"], loaded.Environments.Select(e => e.Name).Order());
        Assert.Equal("a", loaded.Environments.Single(e => e.Name == "B").Variables["v"]);
        Assert.EndsWith("b.yaml", loaded.Environments.Single(e => e.Name == "B").FilePath);
        Assert.EndsWith("c.yaml", loaded.Environments.Single(e => e.Name == "C").FilePath);
        Assert.Equal("sa", loaded.Secrets.Environments["B"]["s"]);
        Assert.Equal("sb", loaded.Secrets.Environments["C"]["s"]);
        Assert.False(loaded.Secrets.Environments.ContainsKey("A"));
    }

    [Fact]
    public void Writer_Delete_RemovesFileAndSecrets()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        store.SaveEnvironment(new EnvironmentSettings { Name = "A" });
        store.SaveSecrets(new SecretSettings { Environments = { ["A"] = new() { ["s"] = "sa" } } });
        Workspace ws = store.Load();

        new WorkspaceVariablesWriter(store).Write(ws, new(), new(), [], [ws.Environments[0]], []);

        Workspace loaded = store.Load();
        Assert.Empty(loaded.Environments);
        Assert.Empty(loaded.Secrets.Environments);
    }
}
