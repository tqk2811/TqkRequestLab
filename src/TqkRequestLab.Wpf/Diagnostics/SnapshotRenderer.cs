using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Wpf.Localization;
using TqkRequestLab.Wpf.Settings;
using TqkRequestLab.Wpf.Settings.Enums;
using TqkRequestLab.Wpf.Settings.Models;
using TqkRequestLab.Wpf.ViewModels;

namespace TqkRequestLab.Wpf.Diagnostics;

/// <summary>
/// Chế độ kiểm tra giao diện không cần màn hình mở khoá: <c>TqkRequestLab.exe --render-snapshots &lt;dir&gt; [workspace]</c>.
/// Mở cửa sổ chính (ngoài màn hình) với workspace mẫu, lần lượt áp Light/Dark × en/vi, render bằng
/// <see cref="RenderTargetBitmap"/> ra PNG rồi thoát. Không đụng settings.json thật của người dùng.
/// </summary>
public class SnapshotRenderer
{
    public const string Switch = "--render-snapshots";

    private readonly Application _app;
    private readonly string _outputDir;
    private readonly string? _workspace;

    public SnapshotRenderer(Application app, string outputDir, string? workspace)
    {
        _app = app;
        _outputDir = Path.GetFullPath(outputDir);
        _workspace = workspace;
    }

    public void Run()
    {
        Directory.CreateDirectory(_outputDir);
        string scratch = Path.Combine(Path.GetTempPath(), "trl-snapshots", Guid.NewGuid().ToString("N"));
        string workspace = _workspace ?? CreateSampleWorkspace(Path.Combine(scratch, "ws"));

        using ThemeManager themes = new(_app);
        UserSettingsStore store = new(Path.Combine(scratch, "settings.json"));
        UserSettings settings = new();

        MainWindow window = new(store, settings, themes)
        {
            Width = 1320,
            Height = 780,
            Left = -32000,
            Top = -32000,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        window.Show();
        window.OpenWorkspace(workspace);
        MainViewModel vm = (MainViewModel)window.DataContext;
        if (FindFirstRequest(vm.RootNodes) is { } request)
        {
            request.IsSelected = true;
            vm.SelectedNode = request;
        }
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        vm.Response = new ResponseViewModel(new RequestResult
        {
            StatusCode = 200,
            ReasonPhrase = "OK",
            ContentType = "application/json",
            Body = Encoding.UTF8.GetBytes("{\"id\":1,\"name\":\"Nguyễn Văn A\",\"roles\":[\"admin\",\"user\"]}"),
            Elapsed = TimeSpan.FromMilliseconds(123),
            Headers = [new ResponseHeader("Content-Type", "application/json")],
            SentRequestLine = "GET https://api.example.com/users/1",
        });

        foreach (AppTheme theme in new[] { AppTheme.Light, AppTheme.Dark })
        {
            foreach (string lang in LocalizationManager.SupportedLanguages)
            {
                // Đi qua SettingsViewModel như người dùng chọn trên title bar (lưu vào settings.json tạm).
                vm.Settings.SelectedTheme = vm.Settings.Themes.First(t => t.Value == theme);
                vm.Settings.SelectedLanguage = vm.Settings.Languages.First(l => l.Value == lang);
                Render(window, $"main-{theme.ToString().ToLowerInvariant()}-{lang}.png");

                PromptWindow prompt = new(LocalizationManager.Instance["Dialog.NewRequest"],
                    LocalizationManager.Instance["Dialog.NewRequestName"], "Lấy danh sách người dùng")
                {
                    Left = -32000,
                    Top = -32000,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                };
                prompt.Show();
                Render(prompt, $"prompt-{theme.ToString().ToLowerInvariant()}-{lang}.png");
                prompt.Close();

                TextInputWindow paste = new(LocalizationManager.Instance["Dialog.PasteImport"],
                    LocalizationManager.Instance["Dialog.PasteImportMessage"],
                    "curl -X POST 'https://api.example.com/users' \\\n  -H 'Content-Type: application/json' \\\n  --data-raw '{\"name\":\"A\"}'")
                {
                    Left = -32000,
                    Top = -32000,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                };
                paste.Show();
                Render(paste, $"paste-{theme.ToString().ToLowerInvariant()}-{lang}.png");
                paste.Close();
            }
        }

        window.Close();
        try { Directory.Delete(scratch, true); } catch (IOException) { }
    }

    private void Render(Window window, string fileName)
    {
        // Chờ binding/layout xử lý xong các thay đổi theme/ngôn ngữ.
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        double dpi = 96;
        int width = (int)Math.Ceiling(window.ActualWidth);
        int height = (int)Math.Ceiling(window.ActualHeight);
        if (width <= 0 || height <= 0) return;

        DrawingVisual visual = new();
        using (DrawingContext dc = visual.RenderOpen())
            dc.DrawRectangle(new VisualBrush(window), null, new Rect(0, 0, width, height));
        RenderTargetBitmap bitmap = new(width, height, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream fs = File.Create(Path.Combine(_outputDir, fileName));
        encoder.Save(fs);
    }

    private static RequestNodeViewModel? FindFirstRequest(IEnumerable<TreeNodeViewModel> nodes)
    {
        foreach (TreeNodeViewModel node in nodes)
        {
            if (node is RequestNodeViewModel r) return r;
            if (node is FolderNodeViewModel f)
            {
                f.IsExpanded = true;
                if (FindFirstRequest(f.Children) is { } found) return found;
            }
        }
        return null;
    }

    private static string CreateSampleWorkspace(string root)
    {
        void Write(string relative, string content)
        {
            string path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        Write("workspace.yaml", "name: Sample API\nformatVersion: 1\n");
        Write("environments/dev.yaml", "name: dev\nvariables:\n  baseUrl: https://api.example.com\n");
        Write("requests/users/_folder.yaml", "name: Users\norder: 10\n");
        Write("requests/users/get-user.req.yaml",
            "kind: http\nname: Get user\norder: 10\nmethod: GET\nurl: \"{{baseUrl}}/users/{{userId}}\"\nheaders:\n  Accept: application/json\n  X-Request-Id: \"{{requestId}}\"\nauth:\n  type: bearer\n  token: \"{{token}}\"\n");
        Write("requests/users/create-user.req.yaml",
            "kind: http\nname: Create user\norder: 20\nmethod: POST\nurl: \"{{baseUrl}}/users\"\nbody:\n  type: json\n  content: |\n    {\"name\": \"A\"}\n");
        Write("requests/health.req.yaml", "kind: http\nname: Health check\norder: 10\nmethod: GET\nurl: \"{{baseUrl}}/health\"\n");
        return root;
    }
}
