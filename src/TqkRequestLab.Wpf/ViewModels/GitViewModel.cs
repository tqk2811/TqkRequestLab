using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TqkRequestLab.Git;
using TqkRequestLab.Git.Models;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Cửa sổ git của workspace: file thay đổi, diff, commit các file đã tick, pull/push nhánh hiện tại.
/// Pull/push chạy nền (libgit2 chặn thread và có thể chờ credential helper). Sở hữu <see cref="GitRepositoryService"/>.
/// </summary>
public partial class GitViewModel : ObservableObject, IDisposable
{
    private static readonly LocalizationManager _loc = LocalizationManager.Instance;

    private readonly GitRepositoryService? _git;
    private bool _disposed;
    private bool _disposeWhenIdle;

    public GitViewModel(string workspaceRoot)
    {
        _git = GitRepositoryService.TryOpen(workspaceRoot);
        _statusText = _git is null ? _loc["Git.NotRepository"] : string.Empty;
        Refresh();
    }

    public bool IsAvailable => _git is not null;

    public ObservableCollection<GitChangeViewModel> Changes { get; } = new();

    [ObservableProperty] private GitChangeViewModel? _selectedChange;
    [ObservableProperty] private string _diffText = string.Empty;
    [ObservableProperty] private string _branchText = string.Empty;
    [ObservableProperty] private string _statusText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    private string _commitMessage = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    [NotifyCanExecuteChangedFor(nameof(PullCommand))]
    [NotifyCanExecuteChangedFor(nameof(PushCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    private bool _isBusy;

    private bool CanRefresh() => IsAvailable && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private void Refresh()
    {
        if (_git is null || _disposed) return;
        string? selected = SelectedChange?.Path;
        Changes.Clear();
        foreach (GitFileChange c in _git.GetChanges())
        {
            GitChangeViewModel item = new(c);
            item.PropertyChanged += (_, _) => CommitCommand.NotifyCanExecuteChanged();
            Changes.Add(item);
        }
        SelectedChange = Changes.FirstOrDefault(c => c.Path == selected) ?? Changes.FirstOrDefault();
        if (SelectedChange is null) DiffText = string.Empty;
        BranchText = _git.Tracking is { } t
            ? _loc.Format("Git.BranchTracking", _git.BranchName, t.Ahead, t.Behind)
            : _loc.Format("Git.Branch", _git.BranchName);
        CommitCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedChangeChanged(GitChangeViewModel? value)
    {
        if (_git is null || value is null) { DiffText = string.Empty; return; }
        try
        {
            DiffText = _git.GetDiff(value.Path);
        }
        catch (Exception ex) when (ex is LibGit2Sharp.LibGit2SharpException or System.IO.IOException)
        {
            DiffText = ex.Message;
        }
    }

    private bool CanCommit() => IsAvailable && !IsBusy && !string.IsNullOrWhiteSpace(CommitMessage) && Changes.Any(c => c.IsSelected && c.CanSelect);

    [RelayCommand(CanExecute = nameof(CanCommit))]
    private void Commit()
    {
        if (_git is null) return;
        try
        {
            string sha = _git.Commit(CommitMessage.Trim(), Changes.Where(c => c.IsSelected && c.CanSelect).Select(c => c.Path));
            StatusText = _loc.Format("Git.Committed", sha[..7]);
            CommitMessage = string.Empty;
        }
        catch (GitException ex)
        {
            StatusText = ex.Message;
        }
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task PullAsync() => RunRemoteAsync(git => _loc.Format("Git.Pulled", git.Pull()));

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task PushAsync() => RunRemoteAsync(git => { git.Push(); return _loc["Git.Pushed"]; });

    private async Task RunRemoteAsync(Func<GitRepositoryService, string> action)
    {
        if (_git is null) return;
        IsBusy = true;
        StatusText = _loc["Git.Working"];
        try
        {
            GitRepositoryService git = _git;
            StatusText = await Task.Run(() => action(git));
        }
        catch (GitException ex)
        {
            StatusText = ex.Message;
        }
        catch (Exception ex) when (ex is LibGit2Sharp.LibGit2SharpException or System.IO.IOException)
        {
            StatusText = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
        if (_disposeWhenIdle)
        {
            Dispose();
            return;
        }
        Refresh();
    }

    /// <summary>
    /// Đóng repo. Đang pull/push trên thread nền thì hoãn tới khi việc đó xong (dispose <see cref="LibGit2Sharp.Repository"/>
    /// giữa chừng làm libgit2 truy cập vùng nhớ đã giải phóng).
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        if (IsBusy)
        {
            _disposeWhenIdle = true;
            return;
        }
        _disposed = true;
        _git?.Dispose();
    }
}
