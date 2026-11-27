using LibGit2Sharp;
using TqkRequestLab.Git;
using TqkRequestLab.Git.Enums;

namespace TqkRequestLab.Tests.Git;

public class GitRepositoryServiceTests
{
    private static void Configure(string path)
    {
        using Repository repo = new(path);
        repo.Config.Set("user.name", "Test", ConfigurationLevel.Local);
        repo.Config.Set("user.email", "test@example.invalid", ConfigurationLevel.Local);
    }

    private static string Root(string gitDir)
    {
        using Repository r = new(gitDir);
        return r.Info.WorkingDirectory;
    }

    [Fact]
    public void TryOpen_OutsideRepo_ReturnsNull()
    {
        using TempDirectory dir = new();
        Assert.Null(GitRepositoryService.TryOpen(dir.Path));
    }

    [Fact]
    public void Status_Diff_Commit()
    {
        using TempDirectory dir = new();
        Repository.Init(dir.Path);
        Configure(dir.Path);
        dir.Write("requests/a.req.yaml", "kind: http\nurl: x\n");

        using GitRepositoryService git = GitRepositoryService.TryOpen(dir.Combine("requests"))!;
        Assert.Equal([("requests/a.req.yaml", GitChangeKind.Added)], git.GetChanges().Select(c => (c.Path, c.Kind)));
        Assert.Contains("+url: x", git.GetDiff("requests/a.req.yaml"));

        git.Commit("first", ["requests/a.req.yaml"]);
        Assert.Empty(git.GetChanges());

        dir.Write("requests/a.req.yaml", "kind: http\nurl: y\n");
        Assert.Equal(GitChangeKind.Modified, git.GetChanges().Single().Kind);
        string diff = git.GetDiff("requests/a.req.yaml");
        Assert.Contains("-url: x", diff);
        Assert.Contains("+url: y", diff);

        Assert.Throws<GitException>(() => git.Commit(" ", ["requests/a.req.yaml"]));
    }

    [Fact]
    public void Push_ThenPull_FromLocalBareRemote()
    {
        using TempDirectory dir = new();
        string remote = dir.Combine("remote.git");
        Repository.Init(remote, isBare: true);
        string a = Repository.Clone(remote, dir.Combine("a"));
        string b = Repository.Clone(remote, dir.Combine("b"));
        string aRoot = Root(a), bRoot = Root(b);
        Configure(aRoot);
        Configure(bRoot);

        File.WriteAllText(Path.Combine(aRoot, "f.txt"), "1");
        using (GitRepositoryService ga = GitRepositoryService.TryOpen(aRoot)!)
        {
            ga.Commit("c1", ["f.txt"]);
            using (Repository r = new(aRoot))
            {
                // Clone repo rỗng chưa có upstream: đặt tracking cho nhánh hiện tại.
                Branch head = r.Head;
                r.Branches.Update(head, x => x.Remote = "origin", x => x.UpstreamBranch = head.CanonicalName);
            }
            ga.Push();
        }

        using (Repository rb = new(bRoot))
        {
            Commands.Fetch(rb, "origin", [], null, null);
            Branch remoteBranch = rb.Branches.First(x => x.IsRemote);
            Branch local = rb.CreateBranch(remoteBranch.FriendlyName.Split('/')[1], remoteBranch.Tip);
            rb.Branches.Update(local, x => x.TrackedBranch = remoteBranch.CanonicalName);
            Commands.Checkout(rb, local);
        }
        File.WriteAllText(Path.Combine(aRoot, "f.txt"), "2");
        using (GitRepositoryService ga = GitRepositoryService.TryOpen(aRoot)!)
        {
            ga.Commit("c2", ["f.txt"]);
            ga.Push();
        }
        using GitRepositoryService gb = GitRepositoryService.TryOpen(bRoot)!;
        Assert.Equal("FastForward", gb.Pull());
        Assert.Equal("2", File.ReadAllText(Path.Combine(bRoot, "f.txt")));
    }
}
