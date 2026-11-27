using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TqkRequestLab.Core.Enums;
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
public partial class SnapshotRenderer
{
    public const string Switch = "--render-snapshots";

    private readonly Application _app;
    private readonly string _outputDir;
    private readonly string? _workspace;
    private ResponseViewModel? _httpResponse;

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
        vm.Response = _httpResponse = new ResponseViewModel(new RequestResult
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
                RenderGrpc(window, vm, $"grpc-{theme.ToString().ToLowerInvariant()}-{lang}.png");
                RenderMcp(window, vm, $"mcp-{theme.ToString().ToLowerInvariant()}-{lang}.png");
                RenderStreaming(window, vm, theme.ToString().ToLowerInvariant(), lang);
                RenderAdvanced(window, vm, workspace, theme.ToString().ToLowerInvariant(), lang);
                RenderEditors(window, workspace, theme.ToString().ToLowerInvariant(), lang);
                SelectHttp(window, vm);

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
        try
        {
            // Snapshot git tạo object chỉ đọc trong workspace mẫu.
            foreach (string f in Directory.EnumerateFiles(scratch, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(scratch, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static RequestNodeViewModel? FindRequest(IEnumerable<TreeNodeViewModel> nodes, Func<RequestItem, bool> match)
    {
        foreach (TreeNodeViewModel node in nodes)
        {
            if (node is RequestNodeViewModel r && match(r.Request.Request)) return r;
            if (node is FolderNodeViewModel f && FindRequest(f.Children, match) is { } found)
            {
                f.IsExpanded = true;
                return found;
            }
        }
        return null;
    }

    private static void Select(Window window, MainViewModel vm, RequestNodeViewModel node)
    {
        node.IsSelected = true;
        vm.SelectedNode = node;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private void SelectHttp(Window window, MainViewModel vm)
    {
        if (FindRequest(vm.RootNodes, r => r is HttpRequestItem) is { } http) Select(window, vm, http);
        vm.Response = _httpResponse;
    }

    /// <summary>Editor gRPC kèm response server streaming giả lập (log stream + trailer).</summary>
    private void RenderGrpc(Window window, MainViewModel vm, string fileName)
    {
        if (FindRequest(vm.RootNodes, r => r is GrpcRequestItem) is not { } node) return;
        Select(window, vm, node);
        if (vm.Editor is GrpcRequestEditorViewModel editor)
        {
            editor.SchemaStatus = LocalizationManager.Instance.Format("Grpc.SchemaLoaded", 1, 4);
            editor.MethodTypeText = LocalizationManager.Instance["Grpc.MethodType.ServerStreaming"];
        }
        StreamMessage[] messages =
        [
            new(TimeSpan.FromMilliseconds(3), StreamDirection.Sent, "{\n  \"name\": \"Lan\"\n}"),
            new(TimeSpan.FromMilliseconds(18), StreamDirection.Received, "{\n  \"message\": \"Xin chào Lan #1\"\n}"),
            new(TimeSpan.FromMilliseconds(26), StreamDirection.Received, "{\n  \"message\": \"Xin chào Lan #2\"\n}"),
        ];
        vm.StreamLog.Clear();
        foreach (StreamMessage m in messages) vm.StreamLog.Add(new StreamMessageViewModel(m));
        vm.Response = new ResponseViewModel(new RequestResult
        {
            StatusCode = 0,
            StatusLabel = "OK",
            IsSuccess = true,
            ContentType = "application/json",
            Body = Encoding.UTF8.GetBytes("[{\"message\":\"Xin chào Lan #1\"},{\"message\":\"Xin chào Lan #2\"}]"),
            Elapsed = TimeSpan.FromMilliseconds(31),
            Headers = [new ResponseHeader("content-type", "application/grpc")],
            Trailers = [new ResponseHeader("grpc-status", "0")],
            Messages = messages,
            SentRequestLine = "http://localhost:5000 /greet.Greeter/SayHelloStream",
        });
        Render(window, fileName);
    }

    /// <summary>Editor MCP với danh sách tool giả lập (không chạy server) và form đối số sinh từ JSON Schema.</summary>
    private void RenderMcp(Window window, MainViewModel vm, string fileName)
    {
        if (FindRequest(vm.RootNodes, r => r is McpRequestItem) is not { } node) return;
        Select(window, vm, node);
        if (vm.Editor is McpRequestEditorViewModel editor)
        {
            using System.Text.Json.JsonDocument schema = System.Text.Json.JsonDocument.Parse(
                "{\"type\":\"object\",\"properties\":{\"text\":{\"type\":\"string\",\"description\":\"Văn bản cần lặp lại\"},\"repeat\":{\"type\":\"integer\"}},\"required\":[\"text\"]}");
            editor.Tools.Clear();
            editor.Tools.Add(new Protocols.Mcp.Models.McpToolInfo("echo", null, "Echo the text back.", schema.RootElement.Clone()));
            editor.Tools.Add(new Protocols.Mcp.Models.McpToolInfo("add", null, "Add two numbers.", schema.RootElement.Clone()));
            editor.SelectedTool = editor.Tools[0];
            editor.ConnectionStatus = LocalizationManager.Instance.Format("Mcp.Connected", "sample 1.0", 2, 1, 1);
        }
        vm.StreamLog.Clear();
        vm.Response = new ResponseViewModel(new RequestResult
        {
            StatusLabel = "OK",
            IsSuccess = true,
            ContentType = "application/json",
            Body = Encoding.UTF8.GetBytes("{\"content\":[{\"type\":\"text\",\"text\":\"xin chào\"}]}"),
            Elapsed = TimeSpan.FromMilliseconds(57),
            SentRequestLine = "stdio: dotnet server.dll | CallTool echo",
        });
        Render(window, fileName);
    }

    /// <summary>Editor SSE (log event giả lập), GraphQL (schema nạp sẵn) và WebSocket (log tin gửi/nhận giả lập).</summary>
    private void RenderStreaming(Window window, MainViewModel vm, string theme, string lang)
    {
        if (FindRequest(vm.RootNodes, r => r is SseRequestItem) is { } sse)
        {
            Select(window, vm, sse);
            vm.StreamLog.Clear();
            vm.StreamLog.Add(new StreamMessageViewModel(new StreamMessage(TimeSpan.FromMilliseconds(40), StreamDirection.Received, "event: tick\nid: 1\n{\"n\":1}")));
            vm.StreamLog.Add(new StreamMessageViewModel(new StreamMessage(TimeSpan.FromMilliseconds(1040), StreamDirection.Received, "event: tick\nid: 2\n{\"n\":2}")));
            vm.StreamLog.Add(new StreamMessageViewModel(new StreamMessage(TimeSpan.FromMilliseconds(1500), StreamDirection.Info, "Stopped (2 events).")));
            vm.Response = new ResponseViewModel(new RequestResult
            {
                StatusCode = 200,
                ReasonPhrase = "OK",
                ContentType = "text/event-stream",
                Body = Encoding.UTF8.GetBytes("event: tick\nid: 1\ndata: {\"n\":1}\n\n"),
                Elapsed = TimeSpan.FromMilliseconds(1500),
                SentRequestLine = "GET https://api.example.com/events",
            });
            Render(window, $"sse-{theme}-{lang}.png");
        }
        if (FindRequest(vm.RootNodes, r => r is GraphQlRequestItem) is { } gql)
        {
            Select(window, vm, gql);
            if (vm.Editor is GraphQlRequestEditorViewModel editor)
                editor.SchemaStatus = LocalizationManager.Instance.Format("GraphQl.SchemaLoaded", 12);
            vm.Response = new ResponseViewModel(new RequestResult
            {
                StatusCode = 200,
                ReasonPhrase = "OK",
                ContentType = "application/json",
                Body = Encoding.UTF8.GetBytes("{\"data\":{\"user\":{\"id\":\"1\",\"name\":\"Nguyễn Văn A\"}}}"),
                Elapsed = TimeSpan.FromMilliseconds(88),
                SentRequestLine = "POST https://api.example.com/graphql",
            });
            Render(window, $"graphql-{theme}-{lang}.png");
        }
        if (FindRequest(vm.RootNodes, r => r is WebSocketRequestItem) is { } ws)
        {
            Select(window, vm, ws);
            if (vm.Editor is WebSocketRequestEditorViewModel editor)
            {
                editor.Log.Clear();
                editor.Log.Add(new StreamMessageViewModel(new StreamMessage(TimeSpan.Zero, StreamDirection.Info, "Connected (subprotocol: chat).")));
                editor.Log.Add(new StreamMessageViewModel(new StreamMessage(TimeSpan.FromMilliseconds(12), StreamDirection.Sent, "{\"type\":\"hello\"}")));
                editor.Log.Add(new StreamMessageViewModel(new StreamMessage(TimeSpan.FromMilliseconds(30), StreamDirection.Received, "{\"type\":\"welcome\",\"user\":\"Lan\"}")));
                editor.Log.Add(new StreamMessageViewModel(new StreamMessage(TimeSpan.FromMilliseconds(31), StreamDirection.Received, "[binary 3 bytes] AQID")));
                editor.ConnectionStatus = LocalizationManager.Instance.Format("Ws.ConnectedWithProtocol", "wss://echo.example.com/ws", "chat");
            }
            vm.Response = null;
            Render(window, $"websocket-{theme}-{lang}.png");
        }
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
        Write("grpc/protos/greet.proto", "syntax = \"proto3\";\npackage greet;\nservice Greeter { rpc SayHelloStream (HelloRequest) returns (stream HelloReply); }\nmessage HelloRequest { string name = 1; }\nmessage HelloReply { string message = 1; }\n");
        Write("grpc/say-hello.grpc.yaml",
            "kind: grpc\nname: Say hello stream\norder: 10\nurl: http://localhost:5000\nsource: protoFiles\nprotoFiles:\n- greet.proto\nservice: greet.Greeter\nmethod: SayHelloStream\nmetadata:\n  authorization: Bearer {{token}}\nbody: |\n  {\n    \"name\": \"Lan\"\n  }\n");
        Write("mcp/local-server.mcp.yaml",
            "kind: mcp\nname: Local server\norder: 10\ntransport: stdio\ncommand: dotnet\nargs:\n- server.dll\noperation: callTool\ntarget: echo\narguments: |\n  {\"text\": \"xin chào\"}\n");
        Write("requests/streaming/events.sse.yaml", "kind: sse\nname: Live events\norder: 10\nmethod: GET\nurl: \"{{baseUrl}}/events\"\nheaders:\n  Last-Event-ID: \"0\"\n");
        Write("requests/streaming/get-user.gql.yaml",
            "kind: graphql\nname: Get user (GraphQL)\norder: 20\nurl: \"{{baseUrl}}/graphql\"\noperationName: GetUser\nquery: |\n  query GetUser($id: ID!) {\n    user(id: $id) {\n      id\n      name\n    }\n  }\ngraphqlVariables: |\n  {\"id\": \"{{userId}}\"}\n");
        Write("requests/streaming/chat.ws.yaml",
            "kind: websocket\nname: Chat socket\norder: 30\nurl: wss://echo.example.com/ws\nsubprotocols:\n- chat\nmessage: |\n  {\"type\": \"hello\"}\n");
        return root;
    }
}
