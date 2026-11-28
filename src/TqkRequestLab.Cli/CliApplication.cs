using System.CommandLine;
using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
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
/// Phân tích tham số bằng System.CommandLine; mọi output/lỗi của thư viện đi qua writer được truyền vào.
/// </summary>
public class CliApplication
{
    public const int ExitSuccess = 0;
    public const int ExitFailed = 1;
    public const int ExitUsage = 2;

    private readonly TextWriter _out;
    private readonly TextWriter _error;

    private readonly RootCommand _root;
    private readonly Argument<string> _workspaceArgument = new("workspace") { Description = "workspace directory (contains the workspace file)" };
    private readonly Option<string> _folderOption = new("--folder") { Description = "run only this folder inside requests/ (segments separated by '/')", HelpName = "path" };
    private readonly Option<string> _envOption = new("--env") { Description = "environment to use", HelpName = "name" };
    private readonly Option<string> _reporterOption = new("--reporter") { Description = "write a report (stdout, or --output)", HelpName = "junit|json" };
    private readonly Option<string> _outputOption = new("--output") { Description = "report file", HelpName = "file" };
    private readonly Option<bool> _bailOption = new("--bail") { Description = "stop at the first failed request" };
    private readonly Option<double> _timeoutOption = new("--timeout") { Description = "per-request timeout in seconds (0 = none)", HelpName = "seconds" };
    private readonly Option<bool> _interactiveOption = new("--interactive") { Description = "allow OAuth2 sign-in in a browser (default: only saved/refreshable tokens)" };

    public CliApplication(TextWriter output, TextWriter error)
    {
        _out = output;
        _error = error;

        _reporterOption.Validators.Add(result =>
        {
            string? value = result.GetValueOrDefault<string>();
            if (value is not null && !(Enum.TryParse(value, true, out ReporterType type) && Enum.IsDefined(type)))
                result.AddError("--reporter must be junit or json.");
        });
        _timeoutOption.DefaultValueFactory = _ => 30;
        _timeoutOption.CustomParser = ParseTimeoutSeconds;

        Command run = new("run", "run every request of a workspace (or one folder) and report the results")
        {
            _workspaceArgument, _folderOption, _envOption, _reporterOption, _outputOption, _bailOption, _timeoutOption, _interactiveOption,
        };
        run.SetAction((parseResult, cancellationToken) => RunCollectionAsync(ReadOptions(parseResult), cancellationToken));
        _root = new RootCommand("trl - run TqkRequestLab workspaces from the command line") { run };
    }

    public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        // "help" từng là lệnh hợp lệ; không có tham số nào thì in trợ giúp nhưng vẫn là lỗi cú pháp (mã 2).
        bool noArgs = args.Length == 0;
        ParseResult parseResult = _root.Parse(noArgs || args[0] == "help" ? ["--help"] : args);
        InvocationConfiguration configuration = new()
        {
            Output = _out,
            Error = _error,
            EnableDefaultExceptionHandler = false,
            // Ctrl+C do Program.cs điều khiển qua cancellationToken; không để thư viện tự hứng ProcessExit.
            ProcessTerminationTimeout = null,
        };
        if (parseResult.Action is ParseErrorAction)
        {
            foreach (ParseError error in parseResult.Errors) _error.WriteLine(error.Message);
            _error.WriteLine("Run 'trl --help' for usage.");
            return ExitUsage;
        }
        try
        {
            int code = await parseResult.InvokeAsync(configuration, cancellationToken);
            return noArgs ? ExitUsage : code;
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

    private static double ParseTimeoutSeconds(ArgumentResult result)
    {
        string text = result.Tokens.Count == 1 ? result.Tokens[0].Value : "";
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
            || double.IsNaN(seconds) || seconds < 0 || seconds > TimeSpan.MaxValue.TotalSeconds)
        {
            result.AddError("--timeout needs a non-negative number of seconds.");
            return 0;
        }
        return seconds;
    }

    private RunOptions ReadOptions(ParseResult parseResult)
    {
        string? reporter = parseResult.GetValue(_reporterOption);
        return new RunOptions
        {
            Workspace = parseResult.GetRequiredValue(_workspaceArgument),
            Folder = parseResult.GetValue(_folderOption),
            Environment = parseResult.GetValue(_envOption),
            Reporter = reporter is null ? null : Enum.Parse<ReporterType>(reporter, ignoreCase: true),
            Output = parseResult.GetValue(_outputOption),
            Bail = parseResult.GetValue(_bailOption),
            Timeout = TimeSpan.FromSeconds(parseResult.GetValue(_timeoutOption)),
            Interactive = parseResult.GetValue(_interactiveOption),
        };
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

    /// <summary>In từng request ngay khi xong (đồng bộ, không qua SynchronizationContext như <see cref="Progress{T}"/>).</summary>
    private sealed class ConsoleProgress(TextWriter writer) : IProgress<CollectionRunItem>
    {
        public void Report(CollectionRunItem value) => CliApplication.Report(writer, value);
    }
}
