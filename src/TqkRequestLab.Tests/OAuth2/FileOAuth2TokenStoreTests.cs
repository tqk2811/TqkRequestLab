using TqkRequestLab.Automation.OAuth2;
using TqkRequestLab.Automation.OAuth2.Models;

namespace TqkRequestLab.Tests.OAuth2;

public class FileOAuth2TokenStoreTests
{
    [Fact]
    public async Task ReaderInAnotherStore_NeverSeesAHalfWrittenFile()
    {
        using TempDirectory dir = new();
        string path = dir.Combine("tokens.json");
        FileOAuth2TokenStore writer = new(path), reader = new(path);
        writer.Set("keep", new OAuth2Token { AccessToken = "keep-token" });
        using CancellationTokenSource stop = new();

        Task write = Task.Run(() =>
        {
            for (int i = 0; i < 100; i++)
                writer.Set("k" + (i % 20), new OAuth2Token { AccessToken = new string('x', 2000) + i });
            stop.Cancel();
        });
        int reads = 0, misses = 0;
        while (!stop.IsCancellationRequested)
        {
            if (reader.Get("keep") is null) misses++;
            reads++;
        }
        await write;

        Assert.True(reads > 0);
        Assert.Equal(0, misses);
        Assert.Empty(Directory.GetFiles(dir.Path, "*.tmp"));
    }

    [Fact]
    public async Task ConcurrentWritersInSeparateStores_DoNotLoseTokens()
    {
        using TempDirectory dir = new();
        string path = dir.Combine("tokens.json");
        Task[] writers = Enumerable.Range(0, 4).Select(w => Task.Run(() =>
        {
            FileOAuth2TokenStore store = new(path); // mỗi store một khoá riêng trong tiến trình, như app và CLI
            for (int i = 0; i < 25; i++) store.Set($"w{w}-{i}", new OAuth2Token { AccessToken = "t" });
        })).ToArray();
        await Task.WhenAll(writers);

        FileOAuth2TokenStore reader = new(path);
        for (int w = 0; w < 4; w++)
            for (int i = 0; i < 25; i++)
                Assert.NotNull(reader.Get($"w{w}-{i}"));
    }
}
