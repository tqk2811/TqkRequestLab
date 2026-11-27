using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.Automation.Scripting.Models;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Wpf.Enums;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Một dòng trong cửa sổ chạy collection.</summary>
public partial class RunnerItemViewModel : ObservableObject
{
    public RunnerItemViewModel(WorkspaceRequest request, string path)
    {
        Request = request;
        Path = path;
    }

    public WorkspaceRequest Request { get; }

    public string Path { get; }

    public string Kind => Request.Request.Kind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    private RunItemState _state = RunItemState.Pending;

    [ObservableProperty] private string _statusText = string.Empty;
    [ObservableProperty] private string _timeText = string.Empty;
    [ObservableProperty] private string _testSummary = string.Empty;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private IReadOnlyList<ScriptTestResult> _tests = [];

    public string StateText => LocalizationManager.Instance["Runner.State." + State];

    public void SetResult(CollectionRunItem item)
    {
        RequestResult r = item.Run.Result;
        State = item.Passed ? RunItemState.Passed : RunItemState.Failed;
        StatusText = r.Error is not null ? "-" : r.StatusLabel ?? r.StatusCode?.ToString() ?? "-";
        TimeText = $"{item.Elapsed.TotalMilliseconds:0} ms";
        Tests = item.Run.Tests;
        TestSummary = Tests.Count == 0 ? string.Empty : $"{Tests.Count(t => t.Passed)}/{Tests.Count}";
        Error = r.Error ?? (item.Run.Test.Error is { } e ? "Test script: " + e : null);
    }

    /// <summary>Đổi ngôn ngữ thì cập nhật chữ trạng thái.</summary>
    public void RefreshText() => OnPropertyChanged(nameof(StateText));
}
