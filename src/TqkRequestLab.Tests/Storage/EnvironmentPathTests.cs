using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.Storage;

/// <summary>Đường dẫn file environment phải giữ theo file đã nạp, không tính lại từ slug của tên.</summary>
public class EnvironmentPathTests
{
    [Fact]
    public void SaveEnvironment_KeepsLoadedFile_WhenNameDiffersFromFileName()
    {
        using TempDirectory dir = new();
        dir.Write("workspace.yaml", "name: W\n");
        dir.Write("environments/staging.yaml", "name: Prod\nvariables:\n  a: 1\n");
        WorkspaceStore store = new(dir.Path);
        EnvironmentSettings env = Assert.Single(store.Load().Environments);

        env.Variables["b"] = "2";
        store.SaveEnvironment(env);

        Assert.False(File.Exists(dir.Combine("environments", "prod.yaml")));
        Assert.Contains("b:", File.ReadAllText(dir.Combine("environments", "staging.yaml")));
    }

    [Fact]
    public void Import_NewEnvironmentWithSameSlug_DoesNotOverwriteExistingFile()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        store.SaveEnvironment(new EnvironmentSettings { Name = "A B", Variables = { ["x"] = "old" } });
        Workspace ws = store.Load();

        ImportedCollection c = ImportedCollection.Create("C");
        c.Environments.Add(new EnvironmentSettings { Name = "A-B", Variables = { ["x"] = "new" } });
        new WorkspaceImporter(store).Import(ws, ws.Requests, c);

        Workspace loaded = store.Load();
        Assert.Equal(2, loaded.Environments.Count);
        Assert.Equal("old", loaded.Environments.Single(e => e.Name == "A B").Variables["x"]);
        Assert.Equal("new", loaded.Environments.Single(e => e.Name == "A-B").Variables["x"]);
    }
}
