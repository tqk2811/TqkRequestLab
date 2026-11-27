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
}
