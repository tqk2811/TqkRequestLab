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

    [Fact]
    public void Commit_OnlyTakesTickedFiles_AndKeepsOtherStagedChanges()
    {
        using TempDirectory dir = new();
        Repository.Init(dir.Path);
        Configure(dir.Path);
        dir.Write("a.txt", "a1");
        dir.Write("b.txt", "b1");
        using GitRepositoryService git = GitRepositoryService.TryOpen(dir.Path)!;
        git.Commit("first", ["a.txt", "b.txt"]);

        dir.Write("a.txt", "a2");
        dir.Write("b.txt", "b2");
        using (Repository r = new(dir.Path)) Commands.Stage(r, "b.txt"); // stage bằng công cụ khác
        git.Commit("only a", ["a.txt"]);

        using Repository repo = new(dir.Path);
        Commit tip = repo.Head.Tip;
        Assert.Equal("only a", tip.MessageShort);
        Assert.Equal("a2", ((Blob)tip["a.txt"].Target).GetContentText());
        Assert.Equal("b1", ((Blob)tip["b.txt"].Target).GetContentText());
        Assert.Equal(FileStatus.ModifiedInIndex, repo.RetrieveStatus("b.txt")); // vẫn còn stage
        Assert.Equal(FileStatus.Unaltered, repo.RetrieveStatus("a.txt"));
        Assert.Single(tip.Parents);
    }

    [Fact]
    public void Commit_StagedRename_RemovesOldPath()
    {
        using TempDirectory dir = new();
        Repository.Init(dir.Path);
        Configure(dir.Path);
        dir.Write("old.txt", "same content here, line 1, line 2");
        using GitRepositoryService git = GitRepositoryService.TryOpen(dir.Path)!;
        git.Commit("first", ["old.txt"]);
        using (Repository r = new(dir.Path)) Commands.Move(r, "old.txt", "new.txt");

        string? renamed = git.GetChanges().Select(c => c.Path).SingleOrDefault();
        Assert.Equal("new.txt", renamed);
        git.Commit("rename", [renamed!]);

        using Repository repo = new(dir.Path);
        Assert.Null(repo.Head.Tip["old.txt"]);
        Assert.NotNull(repo.Head.Tip["new.txt"]);
        Assert.Empty(git.GetChanges());
    }

    [Fact]
    public void Commit_DeletedFile_RemovesIt()
    {
        using TempDirectory dir = new();
        Repository.Init(dir.Path);
        Configure(dir.Path);
        dir.Write("a.txt", "a1");
        using GitRepositoryService git = GitRepositoryService.TryOpen(dir.Path)!;
        git.Commit("first", ["a.txt"]);
        File.Delete(dir.Combine("a.txt"));

        git.Commit("delete", ["a.txt"]);

        Assert.Empty(git.GetChanges());
        Assert.Throws<GitException>(() => git.Commit("again", ["a.txt"]));
    }

    /// <summary>Repo có một commit, remote <c>origin</c> trỏ tới server HTTP, nhánh đã đặt upstream.</summary>
    private static GitRepositoryService LocalWithHttpRemote(TempDirectory dir, string remoteUrl)
    {
        string local = dir.Combine("local");
        Repository.Init(local);
        Configure(local);
        using (Repository r = new(local))
        {
            // Không để credential helper/askpass của máy hỏi người dùng trong test.
            r.Config.Set("credential.helper", "", ConfigurationLevel.Local);
            r.Config.Set("core.askPass", "", ConfigurationLevel.Local);
            r.Network.Remotes.Add("origin", remoteUrl);
        }
        File.WriteAllText(Path.Combine(local, "a.txt"), "a");
        GitRepositoryService git = GitRepositoryService.TryOpen(local)!;
        git.Commit("first", ["a.txt"]);
        using (Repository r = new(local))
            r.Branches.Update(r.Head, x => x.Remote = "origin", x => x.UpstreamBranch = r.Head.CanonicalName);
        return git;
    }

    [Fact]
    public async Task Push_RejectedByServerHook_Throws()
    {
        using TempDirectory dir = new();
        string bare = dir.Combine("srv", "repo.git");
        Repository.Init(bare, isBare: true);
        File.WriteAllText(Path.Combine(bare, "hooks", "pre-receive"), "#!/bin/sh\nexit 1\n");
        await using GitHttpTestServer server = await GitHttpTestServer.StartAsync(dir.Combine("srv"));
        using GitRepositoryService git = LocalWithHttpRemote(dir, server.Address + "/repo.git");

        GitException ex = await Task.Run(() => Assert.Throws<GitException>(git.Push));
        Assert.Contains("rejected", ex.Message, StringComparison.OrdinalIgnoreCase);
        using Repository remote = new(bare);
        Assert.Empty(remote.Branches);
    }

    [Fact]
    public async Task Push_ToHttpServer_Succeeds()
    {
        using TempDirectory dir = new();
        string bare = dir.Combine("srv", "repo.git");
        Repository.Init(bare, isBare: true);
        await using GitHttpTestServer server = await GitHttpTestServer.StartAsync(dir.Combine("srv"));
        using GitRepositoryService git = LocalWithHttpRemote(dir, server.Address + "/repo.git");

        await Task.Run(git.Push);
        using Repository remote = new(bare);
        Assert.Single(remote.Branches);
    }

    [Fact]
    public async Task Push_WithoutCredentials_SaysAuthenticationFailed()
    {
        using TempDirectory dir = new();
        await using GitHttpTestServer server = await GitHttpTestServer.StartAsync(dir.Path);
        server.RequireAuth = true;
        using GitRepositoryService git = LocalWithHttpRemote(dir, server.Address + "/repo.git");

        GitException ex = await Task.Run(() => Assert.Throws<GitException>(git.Push));
        Assert.Contains("Authentication failed", ex.Message);
    }
}
