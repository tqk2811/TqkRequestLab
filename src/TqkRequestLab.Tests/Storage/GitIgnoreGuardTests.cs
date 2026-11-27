using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.Storage;

public class GitIgnoreGuardTests
{
    [Fact]
    public void Initialize_CreatesGitIgnoreWithRequiredEntries()
    {
        using TempDirectory dir = new();
        new WorkspaceStore(dir.Path).Initialize();

        string[] lines = File.ReadAllLines(dir.Combine(".gitignore"));
        Assert.Contains(".secrets.local.yaml", lines);
        Assert.Contains(".trl/", lines);
    }

    [Fact]
    public void Ensure_AppendsOnlyMissing_AndKeepsExistingContent()
    {
        using TempDirectory dir = new();
        dir.Write(".gitignore", "bin/\n/.trl\n");
        WorkspaceStore store = new(dir.Path);

        Assert.True(store.GitIgnore.Ensure());
        Assert.Equal("bin/\n/.trl\n.secrets.local.yaml\n", File.ReadAllText(dir.Combine(".gitignore")));
        Assert.False(store.GitIgnore.Ensure());
    }

    [Fact]
    public void Ensure_FileWithoutTrailingNewline_AddsSeparator()
    {
        using TempDirectory dir = new();
        dir.Write(".gitignore", "bin/\r\nobj/");
        new WorkspaceStore(dir.Path).GitIgnore.Ensure();

        Assert.Equal("bin/\r\nobj/\r\n.secrets.local.yaml\r\n.trl/\r\n", File.ReadAllText(dir.Combine(".gitignore")));
    }

    [Fact]
    public void SaveSecrets_EnsuresGitIgnoreFirst()
    {
        using TempDirectory dir = new();
        new WorkspaceStore(dir.Path).SaveSecrets(new SecretSettings { Variables = { ["t"] = "1" } });

        Assert.Contains(".secrets.local.yaml", File.ReadAllLines(dir.Combine(".gitignore")));
    }
}
