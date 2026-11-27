using System.Globalization;
using TqkRequestLab.Automation;
using TqkRequestLab.Automation.OAuth2;
using TqkRequestLab.Automation.Runner;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.Automation.Scripting;
using TqkRequestLab.Cli.Enums;
using TqkRequestLab.Cli.Models;
using TqkRequestLab.Cli.Reporters;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Cli;

/// <summary>
/// <c>trl run &lt;workspace&gt; [--folder a/b] [--env name] [--reporter junit|json] [--output file] [--bail] [--timeout giây] [--interactive]</c>.
/// Mã thoát: 0 mọi request đạt, 1 có request/test không đạt hoặc bị dừng, 2 sai tham số/không mở được workspace.
/// </summary>
public class CliApplication
{
    public const int ExitSuccess = 0;
    public const int ExitFailed = 1;
    public const int ExitUsage = 2;

    private const string Usage = """
        Usage: trl run <workspace> [options]
          --folder <path>       run only this folder inside requests/ (segments separated by '/')
          --env <name>          environment to use
          --reporter junit|json write a report (stdout, or --output)
          --output <file>       report file
          --bail                stop at the first failed request
          --timeout <seconds>   per-request timeout (default 30, 0 = none)
          --interactive         allow OAuth2 sign-in in a browser (default: only saved/refreshable tokens)
        """;

    private readonly TextWriter _out;
    private readonly TextWriter _error;

    public CliApplication(TextWriter output, TextWriter error)
    {
        _out = output;
        _error = error;
    }

    public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            _out.WriteLine(Usage);
            return args.Length == 0 ? ExitUsage : ExitSuccess;
        }
        if (args[0] != "run")
        {
            _error.WriteLine($"Unknown command '{args[0]}'.");
            _error.WriteLine(Usage);
            return ExitUsage;
        }
        if (!TryParse(args[1..], out RunOptions? options, out string? parseError))
        {
            _error.WriteLine(parseError);
            _error.WriteLine(Usage);
            return ExitUsage;
        }
        try
        {
            return await RunCollectionAsync(options!, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _error.WriteLine("Cancelled.");
            return ExitFailed;
        }
        catch (Exception ex)
        {
            _error.WriteLine("error: " + ex.Message);
            return ExitFailed;
        }
    }

    private async Task<int> RunCollectionAsync(RunOptions options, CancellationToken cancellationToken)
    {
        string root = Path.GetFullPath(options.Workspace);
        if (!File.Exists(Path.Combine(root, WorkspaceLayout.WorkspaceFile)))
        {
            _error.WriteLine($"Not a workspace (missing {WorkspaceLayout.WorkspaceFile}): {root}");
            return ExitUsage;
        }
        WorkspaceStore store = new(root);
        Workspace workspace = store.Load();
        foreach (string loadError in store.LoadErrors) _error.WriteLine("warning: " + loadError);

        EnvironmentSettings? environment = null;
        if (options.Environment is not null)
        {
            environment = workspace.Environments.FirstOrDefault(e => string.Equals(e.Name, options.Environment, StringComparison.OrdinalIgnoreCase));
            if (environment is null)
            {
                _error.WriteLine($"Environment '{options.Environment}' not found. Available: {string.Join(", ", workspace.Environments.Select(e => e.Name))}");
                return ExitUsage;
            }
        }

        WorkspaceFolder? folder = options.Folder is null ? workspace.Requests : FindFolder(workspace.Requests, options.Folder);
        if (folder is null)
        {
            _error.WriteLine($"Folder '{options.Folder}' not found.");
            return ExitUsage;
        }

        using ExecutorSet executors = new();
        using HttpClient oauthHttp = new();
        OAuth2Client oauth = new(oauthHttp, FileOAuth2TokenStore.ForWorkspace(root), new SystemBrowserLauncher())
        {
            // CI không có ai đăng nhập: mặc định chỉ dùng token đã lưu/refresh được, báo lỗi rõ thay vì treo chờ trình duyệt.
            AllowInteractive = options.Interactive,
        };
        RequestPipeline pipeline = new(executors.For, new ScriptRunner(), new OAuth2RequestAuthorizer(oauth));
        CollectionRunner runner = new(pipeline)
        {
            StopOnFailure = options.Bail,
            RequestTimeout = options.Timeout > TimeSpan.Zero ? options.Timeout : null,
        };

        // Báo cáo in ra stdout thì tiến độ sang stderr để stdout chỉ còn báo cáo (dùng được với pipe/redirect).
        TextWriter progress = options.Reporter is not null && options.Output is null ? _error : _out;
        CollectionRunSummary summary = await runner.RunAsync(workspace, folder, environment, new ConsoleProgress(progress), cancellationToken);
        progress.WriteLine();
        progress.WriteLine($"{summary.PassedCount} passed, {summary.FailedCount} failed, {summary.TestCount} test(s), {summary.Elapsed.TotalSeconds:0.##}s"
            + (summary.Stopped ? " (stopped)" : ""));

        if (options.Reporter is { } reporter)
        {
            string report = reporter == ReporterType.Junit ? RunReporters.ToJUnit(summary) : RunReporters.ToJson(summary);
            if (options.Output is null) _out.WriteLine(report);
            else
            {
                string? dir = Path.GetDirectoryName(Path.GetFullPath(options.Output));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                // Ctrl+C chỉ dừng lượt chạy; báo cáo của phần đã chạy vẫn phải ghi ra.
                await File.WriteAllTextAsync(options.Output, report, CancellationToken.None);
            }
        }
        return summary.Success ? ExitSuccess : ExitFailed;
    }

    private static void Report(TextWriter _out, CollectionRunItem item)
    {
        string status = item.Run.Result.StatusLabel ?? item.Run.Result.StatusCode?.ToString(CultureInfo.InvariantCulture) ?? "-";
        _out.WriteLine($"{(item.Passed ? "PASS" : "FAIL")}  {item.Path}  [{status}, {item.Elapsed.TotalMilliseconds:0}ms]");
        if (item.Run.Result.Error is { } error) _out.WriteLine("      " + error);
        if (item.Run.Test.Error is { } testError) _out.WriteLine("      test script: " + testError);
        foreach (var test in item.Run.Tests)
            _out.WriteLine($"      {(test.Passed ? "ok  " : "fail")} {test.Name}{(test.Error is null ? "" : ": " + test.Error)}");
    }

    private static WorkspaceFolder? FindFolder(WorkspaceFolder root, string path)
    {
        WorkspaceFolder? current = root;
        foreach (string segment in path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            current = current.Folders.FirstOrDefault(f =>
                string.Equals(Path.GetFileName(f.DirectoryPath.TrimEnd('/', '\\')), segment, StringComparison.OrdinalIgnoreCase)
                || string.Equals(f.DisplayName, segment, StringComparison.OrdinalIgnoreCase));
            if (current is null) return null;
        }
        return current;
    }

    private static bool TryParse(string[] args, out RunOptions? options, out string? error)
    {
        options = null;
        error = null;
        string? workspace = null, folder = null, env = null, output = null;
        ReporterType? reporter = null;
        bool bail = false, interactive = false;
        TimeSpan timeout = TimeSpan.FromSeconds(30);
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (a)
            {
                case "--folder": folder = Next(); if (folder is null) { error = "--folder needs a value."; return false; } break;
                case "--env": env = Next(); if (env is null) { error = "--env needs a value."; return false; } break;
                case "--output": output = Next(); if (output is null) { error = "--output needs a value."; return false; } break;
                case "--bail": bail = true; break;
                case "--interactive": interactive = true; break;
                case "--reporter":
                    string? r = Next();
                    if (r is null || !Enum.TryParse(r, true, out ReporterType rt) || !Enum.IsDefined(rt)) { error = "--reporter must be junit or json."; return false; }
                    reporter = rt;
                    break;
                case "--timeout":
                    if (!double.TryParse(Next(), NumberStyles.Float, CultureInfo.InvariantCulture, out double s) || s < 0) { error = "--timeout needs seconds."; return false; }
                    timeout = TimeSpan.FromSeconds(s);
                    break;
                default:
                    if (a.StartsWith("--", StringComparison.Ordinal) || workspace is not null) { error = $"Unexpected argument '{a}'."; return false; }
                    workspace = a;
                    break;
            }
        }
        if (workspace is null) { error = "Missing workspace path."; return false; }
        options = new RunOptions { Workspace = workspace, Folder = folder, Environment = env, Reporter = reporter, Output = output, Bail = bail, Timeout = timeout, Interactive = interactive };
        return true;
    }

    /// <summary>In từng request ngay khi xong (đồng bộ, không qua SynchronizationContext như <see cref="Progress{T}"/>).</summary>
    private sealed class ConsoleProgress(TextWriter writer) : IProgress<CollectionRunItem>
    {
        public void Report(CollectionRunItem value) => CliApplication.Report(writer, value);
    }
}
