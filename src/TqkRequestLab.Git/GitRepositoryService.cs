using System.Text;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;
using TqkRequestLab.Git.Enums;
using TqkRequestLab.Git.Models;

namespace TqkRequestLab.Git;

/// <summary>
/// Thao tác git cơ bản trên repo chứa workspace: trạng thái, diff, commit, pull/push (HTTPS qua credential helper hệ thống).
/// Sở hữu và dispose <see cref="Repository"/> tự mở.
/// </summary>
public sealed class GitRepositoryService : IDisposable
{
    private readonly Repository _repo;

    private GitRepositoryService(Repository repo)
    {
        _repo = repo;
    }

    /// <summary>Mở repo chứa <paramref name="path"/> (tìm ngược lên thư mục cha); null nếu không nằm trong repo nào.</summary>
    public static GitRepositoryService? TryOpen(string path)
    {
        string? found = Repository.Discover(path);
        return found is null ? null : new GitRepositoryService(new Repository(found));
    }

    public string WorkingDirectory => _repo.Info.WorkingDirectory;

    public string? BranchName => _repo.Head.FriendlyName;

    /// <summary>Số commit chưa push / chưa pull so với upstream; null nếu nhánh chưa có upstream.</summary>
    public (int Ahead, int Behind)? Tracking => _repo.Head.IsTracking
        ? (_repo.Head.TrackingDetails.AheadBy ?? 0, _repo.Head.TrackingDetails.BehindBy ?? 0)
        : null;

    public IReadOnlyList<GitFileChange> GetChanges()
    {
        List<GitFileChange> list = new();
        foreach (StatusEntry e in _repo.RetrieveStatus(new StatusOptions { IncludeUntracked = true, RecurseUntrackedDirs = true }))
        {
            FileStatus s = e.State;
            if (s == FileStatus.Ignored || s == FileStatus.Unaltered) continue;
            GitChangeKind kind =
                s.HasFlag(FileStatus.Conflicted) ? GitChangeKind.Conflicted
                : s.HasFlag(FileStatus.NewInWorkdir) || s.HasFlag(FileStatus.NewInIndex) ? GitChangeKind.Added
                : s.HasFlag(FileStatus.DeletedFromWorkdir) || s.HasFlag(FileStatus.DeletedFromIndex) ? GitChangeKind.Deleted
                : s.HasFlag(FileStatus.RenamedInIndex) || s.HasFlag(FileStatus.RenamedInWorkdir) ? GitChangeKind.Renamed
                : GitChangeKind.Modified;
            list.Add(new GitFileChange(e.FilePath, kind));
        }
        return list.OrderBy(c => c.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Diff dạng unified của một file, working tree so với HEAD. File mới chưa track thì hiện toàn bộ nội dung.</summary>
    public string GetDiff(string path)
    {
        FileStatus status = _repo.RetrieveStatus(path);
        if (status.HasFlag(FileStatus.NewInWorkdir))
        {
            string full = Path.Combine(WorkingDirectory, path);
            if (!File.Exists(full)) return string.Empty;
            StringBuilder sb = new($"--- /dev/null\n+++ b/{path}\n");
            foreach (string line in File.ReadAllLines(full)) sb.Append('+').Append(line).Append('\n');
            return sb.ToString();
        }
        Patch patch = _repo.Diff.Compare<Patch>(_repo.Head.Tip?.Tree, DiffTargets.Index | DiffTargets.WorkingDirectory, [path]);
        return patch.Content;
    }

    /// <summary>Stage đúng các file trong <paramref name="paths"/> (kể cả file đã xoá) rồi commit.</summary>
    /// <exception cref="GitException">Chưa cấu hình user.name/user.email, hoặc không có gì để commit.</exception>
    public string Commit(string message, IEnumerable<string> paths)
    {
        if (string.IsNullOrWhiteSpace(message)) throw new GitException("Commit message is empty.");
        Signature signature = _repo.Config.BuildSignature(DateTimeOffset.Now)
            ?? throw new GitException("Git user.name / user.email is not configured.");
        List<string> list = paths.ToList();
        if (list.Count == 0) throw new GitException("No files selected.");
        Commands.Stage(_repo, list);
        try
        {
            return _repo.Commit(message, signature, signature).Sha;
        }
        catch (EmptyCommitException ex)
        {
            throw new GitException("Nothing to commit.", ex);
        }
    }

    /// <summary>Fetch rồi merge upstream vào nhánh hiện tại.</summary>
    /// <returns>Trạng thái merge (<c>UpToDate</c>, <c>FastForward</c>, <c>NonFastForward</c>).</returns>
    public string Pull()
    {
        Signature signature = _repo.Config.BuildSignature(DateTimeOffset.Now)
            ?? throw new GitException("Git user.name / user.email is not configured.");
        if (!_repo.Head.IsTracking) throw new GitException($"Branch '{BranchName}' has no upstream.");
        return WithCredentials(provider =>
        {
            MergeResult result = Commands.Pull(_repo, signature, new PullOptions
            {
                FetchOptions = new FetchOptions { CredentialsProvider = provider },
            });
            if (result.Status == MergeStatus.Conflicts) throw new GitException("Pull stopped with merge conflicts; resolve them outside the app.");
            return result.Status.ToString();
        });
    }

    public void Push()
    {
        if (!_repo.Head.IsTracking) throw new GitException($"Branch '{BranchName}' has no upstream.");
        WithCredentials(provider =>
        {
            _repo.Network.Push(_repo.Head, new PushOptions { CredentialsProvider = provider });
            return true;
        });
    }

    private T WithCredentials<T>(Func<CredentialsHandler, T> action)
    {
        GitCredentialHelper helper = new(WorkingDirectory);
        int calls = 0;
        CredentialsHandler provider = (url, user, types) =>
        {
            // libgit2 gọi lại khi credential sai; lần thứ hai thì dừng thay vì lặp mãi.
            if (++calls > 1)
            {
                helper.Report(false);
                throw new GitException("Authentication failed for " + url);
            }
            return helper.Provide(url, user, types);
        };
        try
        {
            T result = action(provider);
            helper.Report(true);
            return result;
        }
        catch (LibGit2SharpException ex)
        {
            throw new GitException(ex.InnerException is GitException inner ? inner.Message : ex.Message, ex);
        }
    }

    public void Dispose() => _repo.Dispose();
}
