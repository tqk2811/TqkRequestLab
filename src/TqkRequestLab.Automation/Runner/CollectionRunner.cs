using System.Diagnostics;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;

namespace TqkRequestLab.Automation.Runner;

/// <summary>
/// Chạy tuần tự mọi request trong một folder (kể cả folder con) theo <c>order</c>: request và folder con
/// xen nhau theo order, trùng order thì request trước. Biến do script đặt được giữ suốt lượt chạy.
/// </summary>
public class CollectionRunner
{
    private readonly RequestPipeline _pipeline;

    public CollectionRunner(RequestPipeline pipeline)
    {
        _pipeline = pipeline;
    }

    /// <summary>Dừng ngay ở request đầu tiên không đạt.</summary>
    public bool StopOnFailure { get; set; }

    /// <summary>Thời gian tối đa cho một request (kể cả script); null là không giới hạn. Stream (SSE...) cần giới hạn này để không chạy mãi.</summary>
    public TimeSpan? RequestTimeout { get; set; }

    /// <summary>Gọi ngay trước khi chạy từng request (trên thread của runner), để giao diện đánh dấu "đang chạy".</summary>
    public Action<WorkspaceRequest>? Starting { get; set; }

    /// <summary>Danh sách request sẽ chạy, đúng thứ tự.</summary>
    public static IReadOnlyList<(WorkspaceRequest Request, string Path)> Plan(WorkspaceFolder folder)
    {
        List<(WorkspaceRequest, string)> list = new();
        Collect(folder, string.Empty, list);
        return list;
    }

    /// <param name="progress">Báo từng request ngay khi chạy xong (gọi trên thread của runner).</param>
    /// <param name="cancellationToken">Huỷ thì dừng sau request đang chạy dở (request đó cũng bị huỷ) và trả kết quả tới đó.</param>
    public async Task<CollectionRunSummary> RunAsync(Workspace workspace, WorkspaceFolder folder, EnvironmentSettings? environment,
        IProgress<CollectionRunItem>? progress = null, CancellationToken cancellationToken = default)
    {
        RequestContextBuilder builder = new(workspace);
        Dictionary<string, string> runtime = new();
        List<CollectionRunItem> items = new();
        Stopwatch total = Stopwatch.StartNew();
        bool stopped = false;

        foreach ((WorkspaceRequest request, string path) in Plan(folder))
        {
            if (cancellationToken.IsCancellationRequested) { stopped = true; break; }
            Starting?.Invoke(request);
            Stopwatch sw = Stopwatch.StartNew();
            RequestRunResult run;
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (RequestTimeout is { } limit) timeout.CancelAfter(limit);
            try
            {
                RequestExecutionContext context = builder.Build(request.Request, request.Parent, environment);
                run = await _pipeline.RunAsync(context, runtime, cancellationToken: timeout.Token);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                stopped = true;
                break;
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                run = new RequestRunResult { Result = new RequestResult { Error = $"Timed out after {RequestTimeout!.Value.TotalSeconds:0.#}s." } };
            }
            catch (Exception ex)
            {
                run = new RequestRunResult { Result = new RequestResult { Error = ex.Message } };
            }
            CollectionRunItem item = new(request, path, run, sw.Elapsed);
            items.Add(item);
            progress?.Report(item);
            if (StopOnFailure && !item.Passed) { stopped = true; break; }
        }

        return new CollectionRunSummary { Name = folder.DisplayName, Items = items, Stopped = stopped, Elapsed = total.Elapsed };
    }

    private static void Collect(WorkspaceFolder folder, string prefix, List<(WorkspaceRequest, string)> list)
    {
        var entries = folder.Requests.Select(r => (Order: r.Request.Order, Kind: 0, Request: (WorkspaceRequest?)r, Folder: (WorkspaceFolder?)null))
            .Concat(folder.Folders.Select(f => (Order: f.Settings.Order, Kind: 1, Request: (WorkspaceRequest?)null, Folder: (WorkspaceFolder?)f)))
            .OrderBy(e => e.Order).ThenBy(e => e.Kind); // OrderBy ổn định: giữ thứ tự đã sắp của từng danh sách
        foreach (var e in entries)
        {
            if (e.Request is not null) list.Add((e.Request, prefix + e.Request.Request.Name));
            else Collect(e.Folder!, prefix + e.Folder!.DisplayName + "/", list);
        }
    }
}
