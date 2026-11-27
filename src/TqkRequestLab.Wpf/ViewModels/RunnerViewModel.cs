using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TqkRequestLab.Automation;
using TqkRequestLab.Automation.Runner;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Wpf.Enums;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Cửa sổ chạy cả folder: liệt kê trước các request theo thứ tự, chạy tuần tự, hiện kết quả từng request và test, dừng được.
/// Không sở hữu <see cref="RequestPipeline"/> (của <see cref="MainViewModel"/>).
/// </summary>
public partial class RunnerViewModel : ObservableObject, IDisposable
{
    private static readonly LocalizationManager _loc = LocalizationManager.Instance;

    private readonly Workspace _workspace;
    private readonly WorkspaceFolder _folder;
    private readonly EnvironmentSettings? _environment;
    private readonly RequestPipeline _pipeline;
    private CancellationTokenSource? _cts;

    public RunnerViewModel(Workspace workspace, WorkspaceFolder folder, EnvironmentSettings? environment, RequestPipeline pipeline)
    {
        _workspace = workspace;
        _folder = folder;
        _environment = environment;
        _pipeline = pipeline;
        foreach ((WorkspaceRequest request, string path) in CollectionRunner.Plan(folder))
            Items.Add(new RunnerItemViewModel(request, path));
        _summaryText = _loc.Format("Runner.Ready", Items.Count);
        _loc.CultureChanged += OnCultureChanged;
    }

    public string FolderName => _folder.DisplayName;

    public string EnvironmentName => _environment?.Name ?? _loc["App.NoEnvironment"];

    public ObservableCollection<RunnerItemViewModel> Items { get; } = new();

    [ObservableProperty] private RunnerItemViewModel? _selectedItem;
    [ObservableProperty] private bool _stopOnFailure;
    [ObservableProperty] private string _summaryText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    private bool _isRunning;

    private bool CanStart() => !IsRunning && Items.Count > 0;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        foreach (RunnerItemViewModel item in Items)
        {
            item.State = RunItemState.Pending;
            item.StatusText = item.TimeText = item.TestSummary = string.Empty;
            item.Error = null;
            item.Tests = [];
        }
        Dictionary<WorkspaceRequest, RunnerItemViewModel> byRequest = Items.ToDictionary(i => i.Request);
        CollectionRunner runner = new(_pipeline)
        {
            StopOnFailure = StopOnFailure,
            Starting = r => { if (byRequest.TryGetValue(r, out RunnerItemViewModel? i)) i.State = RunItemState.Running; },
        };
        _cts = new CancellationTokenSource();
        IsRunning = true;
        SummaryText = _loc["Runner.Running"];
        try
        {
            // Chạy trên UI thread: runner không dùng ConfigureAwait(false) nên tiến độ báo về đúng thread này.
            CollectionRunSummary summary = await runner.RunAsync(_workspace, _folder, _environment,
                new ActionProgress(item => { if (byRequest.TryGetValue(item.Request, out RunnerItemViewModel? i)) i.SetResult(item); }), _cts.Token);
            foreach (RunnerItemViewModel item in Items)
                if (item.State is RunItemState.Pending or RunItemState.Running) item.State = RunItemState.Skipped;
            SummaryText = _loc.Format(summary.Stopped ? "Runner.SummaryStopped" : "Runner.Summary",
                summary.PassedCount, summary.FailedCount, summary.TestCount - summary.FailedTestCount, summary.TestCount, summary.Elapsed.TotalSeconds);
        }
        finally
        {
            IsRunning = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    private bool CanStop() => IsRunning;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop() => _cts?.Cancel();

    private void OnCultureChanged()
    {
        foreach (RunnerItemViewModel item in Items) item.RefreshText();
        OnPropertyChanged(nameof(EnvironmentName));
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _loc.CultureChanged -= OnCultureChanged;
    }

    private sealed class ActionProgress(Action<CollectionRunItem> report) : IProgress<CollectionRunItem>
    {
        public void Report(CollectionRunItem value) => report(value);
    }
}
