using System.Text;
using TqkRequestLab.Automation;
using TqkRequestLab.Automation.Runner;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.Automation.Scripting;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.Runner;

public class CollectionRunnerTests
{
    /// <summary>Trả status lấy từ đuôi URL (vd <c>http://h/404</c>), ghi lại URL đã gửi.</summary>
    private sealed class FakeExecutor : IRequestExecutor
    {
        public List<string> Urls { get; } = new();
        public Func<Task>? BeforeSend;

        public string Kind => HttpRequestItem.KindName;

        public async Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
        {
            if (BeforeSend is not null) await BeforeSend();
            cancellationToken.ThrowIfCancellationRequested();
            string url = context.Variables.Resolve(((HttpRequestItem)context.Request).Url);
            Urls.Add(url);
            return new RequestResult { StatusCode = int.Parse(url[(url.LastIndexOf('/') + 1)..]), Body = Encoding.UTF8.GetBytes("{\"next\":\"200\"}") };
        }
    }

    private static (Workspace, WorkspaceStore) CreateWorkspace(TempDirectory dir)
    {
        WorkspaceStore store = new(dir.Path);
        store.Initialize("w");
        Workspace ws = store.Load();
        store.CreateRequest(ws.Requests, new HttpRequestItem
        {
            Name = "first",
            Order = 10,
            Url = "http://h/200",
            Scripts = new RequestScripts { Test = "trl.variables.set('code', trl.response.json().next); trl.test('200', () => trl.expect(trl.response.status).toBe(200));" },
        });
        WorkspaceFolder sub = store.CreateFolder(ws.Requests, "sub");
        sub.Settings.Order = 15;
        store.SaveFolderSettings(sub);
        store.CreateRequest(sub, new HttpRequestItem { Name = "inner", Order = 10, Url = "http://h/{{code}}" });
        store.CreateRequest(ws.Requests, new HttpRequestItem
        {
            Name = "last",
            Order = 20,
            Url = "http://h/404",
            Scripts = new RequestScripts { Test = "trl.test('is 200', () => trl.expect(trl.response.status).toBe(200));" },
        });
        return (store.Load(), store);
    }

    [Fact]
    public async Task RunsInOrder_ShareRuntimeVariables_AndReportsFailures()
    {
        using TempDirectory dir = new();
        (Workspace ws, _) = CreateWorkspace(dir);
        FakeExecutor executor = new();
        CollectionRunner runner = new(new RequestPipeline(_ => executor, new ScriptRunner(), null));
        List<string> reported = new();

        CollectionRunSummary summary = await runner.RunAsync(ws, ws.Requests, null, new SyncProgress(i => reported.Add(i.Path)));

        Assert.Equal(["first", "sub/inner", "last"], summary.Items.Select(i => i.Path));
        Assert.Equal(["first", "sub/inner", "last"], reported);
        Assert.Equal("http://h/200", executor.Urls[1]); // {{code}} lấy từ script test của request trước
        Assert.Equal(2, summary.PassedCount);
        Assert.Equal(1, summary.FailedCount);
        Assert.False(summary.Success);
        Assert.False(summary.Stopped);
    }

    [Fact]
    public async Task StopOnFailure_StopsAtFirstFailedRequest()
    {
        using TempDirectory dir = new();
        (Workspace ws, WorkspaceStore store) = CreateWorkspace(dir);
        WorkspaceRequest first = ws.Requests.Requests[0];
        first.Request.Scripts.Test = "trl.test('x', () => trl.expect(1).toBe(2));";
        store.SaveRequest(first);
        ws = store.Load();
        FakeExecutor executor = new();
        CollectionRunner runner = new(new RequestPipeline(_ => executor, new ScriptRunner(), null)) { StopOnFailure = true };

        CollectionRunSummary summary = await runner.RunAsync(ws, ws.Requests, null);

        Assert.Single(summary.Items);
        Assert.True(summary.Stopped);
    }

    [Fact]
    public async Task Cancel_StopsAndKeepsCompletedItems()
    {
        using TempDirectory dir = new();
        (Workspace ws, _) = CreateWorkspace(dir);
        using CancellationTokenSource cts = new();
        FakeExecutor executor = new();
        executor.BeforeSend = () => { if (executor.Urls.Count == 1) cts.Cancel(); return Task.CompletedTask; };
        CollectionRunner runner = new(new RequestPipeline(_ => executor, new ScriptRunner(), null));

        CollectionRunSummary summary = await runner.RunAsync(ws, ws.Requests, null, cancellationToken: cts.Token);

        Assert.Single(summary.Items);
        Assert.True(summary.Stopped);
    }

    private sealed class SyncProgress(Action<CollectionRunItem> report) : IProgress<CollectionRunItem>
    {
        public void Report(CollectionRunItem value) => report(value);
    }
}
