using LibGit2Sharp;
using TqkRequestLab.McpHost;

namespace TqkRequestLab.Tests.McpHost;

/// <summary>Workspace là thư mục con của repo: git tool của AI chỉ thấy/commit file trong workspace.</summary>
public class WorkspaceGitTests
{
    private static (TempDirectory Dir, WorkspaceGit Git) Setup()
    {
        TempDirectory dir = new();
        Repository.Init(dir.Path);
        using (Repository repo = new(dir.Path))
        {
            repo.Config.Set("user.name", "Test", ConfigurationLevel.Local);
            repo.Config.Set("user.email", "test@example.invalid", ConfigurationLevel.Local);
        }
        dir.Write("ws/requests/a.req.yaml", "kind: http\nurl: x\n");
        dir.Write("other.txt", "secret\n");
        return (dir, new WorkspaceGit(dir.Combine("ws")));
    }

    [Fact]
    public void Status_ListsOnlyWorkspaceFiles()
    {
        (TempDirectory dir, WorkspaceGit git) = Setup();
        using (dir)
            Assert.Equal(["ws/requests/a.req.yaml"], git.GetStatus().Changes.Select(c => c.Path));
    }

    [Fact]
    public void DiffAll_ExcludesFilesOutsideWorkspace()
    {
        (TempDirectory dir, WorkspaceGit git) = Setup();
        using (dir)
        {
            string diff = git.GetDiff(null);
            Assert.Contains("+url: x", diff);
            Assert.DoesNotContain("secret", diff);
        }
    }

    [Theory]
    [InlineData("other.txt")]
    [InlineData("ws/../other.txt")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("/other.txt")]
    public void Diff_RejectsPathOutsideWorkspace(string path)
    {
        (TempDirectory dir, WorkspaceGit git) = Setup();
        using (dir)
            Assert.Throws<WorkspaceOperationException>(() => git.GetDiff(path));
    }

    [Fact]
    public void Commit_RejectsPathOutsideWorkspace()
    {
        (TempDirectory dir, WorkspaceGit git) = Setup();
        using (dir)
        {
            Assert.Throws<WorkspaceOperationException>(() => git.Commit("m", ["other.txt"]));
            using Repository repo = new(dir.Path);
            Assert.Null(repo.Head.Tip);
        }
    }

    [Fact]
    public void ResolveCommitFiles_DefaultsToWorkspaceChanges_AndCommitLeavesOthers()
    {
        (TempDirectory dir, WorkspaceGit git) = Setup();
        using (dir)
        {
            IReadOnlyList<string> files = git.ResolveCommitFiles(null);
            Assert.Equal(["ws/requests/a.req.yaml"], files);
            Assert.Equal(["ws/requests/a.req.yaml"], git.ResolveCommitFiles(["ws\\requests\\.\\a.req.yaml"]));

            git.Commit("m", files);
            using Repository repo = new(dir.Path);
            Assert.Null(repo.Head.Tip.Tree["other.txt"]);
            Assert.Equal(FileStatus.NewInWorkdir, repo.RetrieveStatus("other.txt"));
        }
    }
}
