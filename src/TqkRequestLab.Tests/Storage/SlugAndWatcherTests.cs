using TqkRequestLab.Storage;
using TqkRequestLab.Storage.Helpers;

namespace TqkRequestLab.Tests.Storage;

public class SlugAndWatcherTests
{
    [Theory]
    [InlineData("Get user", "get-user")]
    [InlineData("  Tạo người dùng mới! ", "tao-nguoi-dung-moi")]
    [InlineData("Đăng nhập / OAuth2", "dang-nhap-oauth2")]
    [InlineData("***", "untitled")]
    [InlineData("", "untitled")]
    public void ToSlug(string input, string expected) => Assert.Equal(expected, SlugHelper.ToSlug(input));

    [Fact]
    public async Task Watcher_ReportsExternalChange_ButNotOwnWrites()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        using WorkspaceWatcher watcher = new(dir.Path, store.Files, TimeSpan.FromMilliseconds(100));
        List<string> changed = new();
        watcher.Changed += paths => { lock (changed) changed.AddRange(paths); };

        store.CreateRequest(store.Load().Requests, new Core.Models.HttpRequestItem { Name = "Own" });
        await Task.Delay(600);
        lock (changed) Assert.DoesNotContain(changed, p => p.EndsWith("own.req.yaml"));

        File.WriteAllText(dir.Combine("requests", "external.req.yaml"), "kind: http\nname: Ext\n");
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(100);
            lock (changed) if (changed.Any(p => p.EndsWith("external.req.yaml"))) return;
        }
        Assert.Fail("External change was not reported.");
    }

    /// <summary>
    /// Windows báo <c>Changed</c> trễ cho thư mục cha khi metadata của nó được ghi (vd lúc nạp workspace vừa tạo),
    /// dù không file nào đổi; lỗi cũ: app báo "nạp lại sau thay đổi bên ngoài" ngay sau khi mở.
    /// </summary>
    [Fact]
    public async Task Watcher_IgnoresDirectoryMetadataChange_AfterLoad()
    {
        using TempDirectory dir = new();
        dir.Write("workspace.yaml", "name: S\nformatVersion: 1\n");
        dir.Write("requests/users/_folder.yaml", "name: Users\norder: 10\n");
        dir.Write("requests/health.req.yaml", "kind: http\nname: H\n");
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        using WorkspaceWatcher watcher = new(dir.Path, store.Files, TimeSpan.FromMilliseconds(50));
        List<string> changed = new();
        watcher.Changed += paths => { lock (changed) changed.AddRange(paths); };

        store.Load();
        await Task.Delay(800);
        lock (changed) Assert.Empty(changed);
    }

    /// <summary>
    /// Sự kiện của FileSystemWatcher tới trên thread khác, có thể trước khi <c>FileWritten</c> kịp phát;
    /// handler chậm đứng trước watcher giả lập đúng khe đua đó (lỗi cũ: watcher báo cả file app tự ghi).
    /// </summary>
    [Fact]
    public async Task Watcher_IgnoresOwnWrite_WhenFsEventArrivesBeforeFileWritten()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        store.Files.FileWritten += _ => Thread.Sleep(500);
        using WorkspaceWatcher watcher = new(dir.Path, store.Files, TimeSpan.FromMilliseconds(50));
        List<string> changed = new();
        watcher.Changed += paths => { lock (changed) changed.AddRange(paths); };

        store.CreateRequest(store.Load().Requests, new Core.Models.HttpRequestItem { Name = "Slow" });
        await Task.Delay(400);
        lock (changed) Assert.DoesNotContain(changed, p => p.EndsWith("slow.req.yaml"));
    }
}
