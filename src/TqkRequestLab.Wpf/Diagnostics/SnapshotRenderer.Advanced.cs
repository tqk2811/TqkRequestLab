using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LibGit2Sharp;
using TqkRequestLab.Automation;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.Automation.Scripting;
using TqkRequestLab.Automation.Scripting.Models;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage;
using TqkRequestLab.Wpf.Localization;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf.Diagnostics;

/// <summary>Snapshot các màn hình bước 5: OAuth2, script/test, chạy collection, git.</summary>
public partial class SnapshotRenderer
{
    private void RenderAdvanced(Window window, MainViewModel vm, string workspace, string theme, string lang)
    {
        LocalizationManager loc = LocalizationManager.Instance;
        if (FindRequest(vm.RootNodes, r => r is HttpRequestItem) is { } http) Select(window, vm, http);
        if (vm.Editor is RequestEditorViewModel editor)
        {
            editor.AuthType = AuthType.OAuth2;
            editor.GrantType = OAuth2GrantType.AuthorizationCode;
            editor.AuthorizationUrl = "https://login.example.com/authorize";
            editor.TokenUrl = "https://login.example.com/token";
            editor.ClientId = "trl-desktop";
            editor.Scope = "openid profile api.read";
            editor.OAuthStatus = loc.Format("Auth.TokenExpires", "28/11/2026 17:30");
            SelectTab(window, loc["Tab.Auth"]);
            Render(window, $"oauth-{theme}-{lang}.png");

            editor.PreRequestScript = "trl.request.headers['X-Request-Id'] = String(Date.now());\ntrl.variables.set('userId', '1');\n";
            editor.TestScript = "trl.test('status 200', () => trl.expect(trl.response.status).toBe(200));\ntrl.test('has name', () => trl.expect(trl.response.json()).toHaveProperty('name'));\n";
            SelectTab(window, loc["Tab.Scripts"]);
            vm.Response = new ResponseViewModel(new RequestRunResult
            {
                Result = _httpResponse!.Result,
                Test = new ScriptRunResult
                {
                    Tests = [new ScriptTestResult("status 200", true), new ScriptTestResult("has email", false, "expected {\"id\":1} to have property \"email\"")],
                    Logs = ["user = Nguyễn Văn A"],
                },
            });
            SelectTab(window, loc["Tab.Tests"]);
            Render(window, $"scripts-{theme}-{lang}.png");
            editor.LoadFromModel();
            SelectTab(window, loc["Tab.Headers"]);
            SelectTab(window, loc["Tab.Body"]);
        }

        RenderRunner(workspace, theme, lang);
        RenderGit(workspace, theme, lang);
        RenderMcpServer(vm, theme, lang);
    }

    /// <summary>Cửa sổ cài đặt MCP server (server không bật trong snapshot để khỏi chiếm cổng thật).</summary>
    private void RenderMcpServer(MainViewModel vm, string theme, string lang)
    {
        McpServerWindow window = new(vm.Mcp) { Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        window.Show();
        Render(window, $"mcp-server-{theme}-{lang}.png");
        window.Close();
    }

    private void RenderRunner(string workspace, string theme, string lang)
    {
        WorkspaceStore store = new(workspace);
        Workspace ws = store.Load();
        RequestPipeline pipeline = new(_ => null, new ScriptRunner(), null);
        using RunnerViewModel runner = new(ws, ws.Requests, ws.Environments.FirstOrDefault(), pipeline);
        int n = 0;
        foreach (RunnerItemViewModel item in runner.Items)
        {
            n++;
            if (n > 4) break;
            bool ok = n != 3;
            item.SetResult(new CollectionRunItem(item.Request, item.Path, new RequestRunResult
            {
                Result = new RequestResult { StatusCode = ok ? 200 : 404, ReasonPhrase = ok ? "OK" : "Not Found" },
                Test = new ScriptRunResult
                {
                    Tests = ok ? [new ScriptTestResult("status 200", true)] : [new ScriptTestResult("status 200", false, "expected 404 to be 200")],
                },
            }, TimeSpan.FromMilliseconds(40 + n * 17)));
        }
        if (runner.Items.Count > 4) runner.Items[4].State = Enums.RunItemState.Running;
        runner.SelectedItem = runner.Items.Count > 2 ? runner.Items[2] : null;
        runner.SummaryText = LocalizationManager.Instance.Format("Runner.Summary", 3, 1, 3, 4, 0.42);
        RunnerWindow window = new(runner) { Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        window.Show();
        Render(window, $"runner-{theme}-{lang}.png");
        window.Close();
    }

    private void RenderGit(string workspace, string theme, string lang)
    {
        if (!Repository.IsValid(workspace))
        {
            Repository.Init(workspace);
            using Repository repo = new(workspace);
            repo.Config.Set("user.name", "Snapshot", ConfigurationLevel.Local);
            repo.Config.Set("user.email", "snapshot@example.invalid", ConfigurationLevel.Local);
            Commands.Stage(repo, "*");
            Signature sig = new("Snapshot", "snapshot@example.invalid", DateTimeOffset.Now);
            repo.Commit("init", sig, sig);
            string health = Path.Combine(workspace, "requests", "health.req.yaml");
            File.AppendAllText(health, "headers:\n  Accept: application/json\n", Encoding.UTF8);
            File.WriteAllText(Path.Combine(workspace, "requests", "status.req.yaml"), "kind: http\nname: Status\nurl: \"{{baseUrl}}/status\"\n");
        }
        GitViewModel git = new(workspace) { CommitMessage = "Add status request" };
        git.SelectedChange = git.Changes.FirstOrDefault(c => c.Path.EndsWith("health.req.yaml", StringComparison.Ordinal)) ?? git.SelectedChange;
        GitWindow window = new(git) { Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        window.Show();
        Render(window, $"git-{theme}-{lang}.png");
        window.Close();
    }

    /// <summary>Chọn mọi <see cref="TabItem"/> có tiêu đề (chuỗi hoặc TextBlock đầu tiên) bằng <paramref name="header"/>.</summary>
    private static void SelectTab(DependencyObject root, string header)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is TabControl tabs)
                foreach (TabItem item in tabs.Items.OfType<TabItem>())
                    if (HeaderText(item.Header) == header) item.IsSelected = true;
            SelectTab(child, header);
        }
        if (root is Window w) w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private static string? HeaderText(object? header) => header switch
    {
        string s when s.StartsWith(Localization.LocalizationManager.Instance["Tab.Tests"], StringComparison.Ordinal) => Localization.LocalizationManager.Instance["Tab.Tests"],
        string s => s,
        TextBlock t => t.Text,
        Panel p => p.Children.OfType<TextBlock>().FirstOrDefault()?.Text,
        _ => null,
    };
}
