using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Web;
using TqkRequestLab.Automation;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.OAuth2;
using TqkRequestLab.Automation.OAuth2.Interfaces;
using TqkRequestLab.Automation.OAuth2.Models;
using TqkRequestLab.Automation.Scripting;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Protocols.Http;

namespace TqkRequestLab.Tests.OAuth2;

/// <summary>Lỗi phụ của OAuth2: gom lỗi, redirect loopback, 401 và chế độ không tương tác.</summary>
public class OAuth2RobustnessTests
{
    private sealed class DelegateBrowser(Func<Uri, Task> navigate) : IBrowserLauncher
    {
        public Task? Navigation { get; private set; }
        public int Opens;

        public void Open(Uri uri)
        {
            Opens++;
            Navigation = Task.Run(() => navigate(uri));
        }
    }

    private sealed class ThrowingBrowser : IBrowserLauncher
    {
        public void Open(Uri uri) => throw new Win32Exception(2, "No browser.");
    }

    private static VariableResolver Vars(string address) => new([new Dictionary<string, string> { ["base"] = address }]);

    private static AuthSettings AuthCode(string? redirect = null) => new()
    {
        Type = AuthType.OAuth2,
        GrantType = OAuth2GrantType.AuthorizationCode,
        AuthorizationUrl = "{{base}}/authorize",
        TokenUrl = "{{base}}/token",
        ClientId = OAuth2TestServer.ClientId,
        RedirectUri = redirect,
    };

    private static async Task<HttpStatusCode> GetAsync(string url)
    {
        using HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false });
        using HttpResponseMessage response = await http.GetAsync(url);
        return response.StatusCode;
    }

    private static async Task FollowAsync(Uri uri)
    {
        using HttpClient http = new();
        using HttpResponseMessage _ = await http.GetAsync(uri);
    }

    [Fact]
    public async Task InvalidTokenUrl_IsReportedAsOAuth2Exception()
    {
        using TempDirectory dir = new();
        using HttpClient http = new();
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), new ThrowingBrowser());
        AuthSettings auth = new() { Type = AuthType.OAuth2, TokenUrl = "not a url", ClientId = "c" };

        await Assert.ThrowsAsync<OAuth2Exception>(() => client.GetTokenAsync(auth, new VariableResolver([])));
    }

    [Fact]
    public async Task TokenEndpointTimeout_IsReportedAsOAuth2Exception()
    {
        using TcpListener silent = new(IPAddress.Loopback, 0);
        silent.Start(); // nhận kết nối nhưng không bao giờ trả lời
        int port = ((IPEndPoint)silent.LocalEndpoint).Port;
        using TempDirectory dir = new();
        using HttpClient http = new() { Timeout = TimeSpan.FromMilliseconds(300) };
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), new ThrowingBrowser());
        AuthSettings auth = new() { Type = AuthType.OAuth2, TokenUrl = $"http://127.0.0.1:{port}/token", ClientId = "c" };

        OAuth2Exception ex = await Assert.ThrowsAsync<OAuth2Exception>(() => client.GetTokenAsync(auth, new VariableResolver([])));
        Assert.Contains("timed out", ex.Message);
    }

    [Fact]
    public async Task CallerCancellation_StaysOperationCanceled()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), new DelegateBrowser(_ => Task.CompletedTask));
        using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetTokenAsync(AuthCode(), Vars(server.Address), cancellationToken: cts.Token));
    }

    [Fact]
    public async Task BrowserFailure_IsReportedAsOAuth2Exception()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), new ThrowingBrowser());

        OAuth2Exception ex = await Assert.ThrowsAsync<OAuth2Exception>(() => client.GetTokenAsync(AuthCode(), Vars(server.Address)));
        Assert.Contains("No browser", ex.Message);
    }

    [Fact]
    public async Task RedirectWithWrongState_Gets400_AndListenerKeepsWaiting()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        HttpStatusCode? wrongStateStatus = null;
        DelegateBrowser browser = new(async uri =>
        {
            string redirect = HttpUtility.ParseQueryString(uri.Query)["redirect_uri"]!;
            wrongStateStatus = await GetAsync(redirect + "?code=evil&state=other");
            await FollowAsync(uri);
        });
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), browser) { AuthorizationTimeout = TimeSpan.FromSeconds(20) };

        OAuth2Token token = await client.GetTokenAsync(AuthCode(), Vars(server.Address));
        await browser.Navigation!;

        Assert.StartsWith("access-", token.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, wrongStateStatus);
    }

    [Fact]
    public async Task HungConnection_DoesNotBlockTheRealRedirect()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        using TcpClient hung = new();
        DelegateBrowser browser = new(async uri =>
        {
            Uri redirect = new(HttpUtility.ParseQueryString(uri.Query)["redirect_uri"]!);
            await hung.ConnectAsync(IPAddress.Loopback, redirect.Port); // mở kết nối rồi không gửi gì
            await Task.Delay(100);
            await FollowAsync(uri);
        });
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), browser)
        {
            AuthorizationTimeout = TimeSpan.FromSeconds(15),
            RedirectReadTimeout = TimeSpan.FromMilliseconds(500),
        };

        OAuth2Token token = await client.GetTokenAsync(AuthCode(), Vars(server.Address));
        Assert.StartsWith("access-", token.AccessToken);
    }

    [Theory]
    [InlineData("::1", "http://[::1]:{0}/cb")]
    [InlineData("localhost", "http://localhost:{0}/cb")]
    public async Task ConfiguredLoopbackHost_IsListenedOn_AndSentUnchanged(string host, string template)
    {
        if (host == "::1" && !Socket.OSSupportsIPv6) return;
        int port = FreePort(host == "::1" ? IPAddress.IPv6Loopback : IPAddress.Loopback);
        string redirect = string.Format(template, port);
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        string? sentRedirect = null;
        DelegateBrowser browser = new(async uri =>
        {
            sentRedirect = HttpUtility.ParseQueryString(uri.Query)["redirect_uri"];
            await FollowAsync(uri);
        });
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), browser) { AuthorizationTimeout = TimeSpan.FromSeconds(15) };

        OAuth2Token token = await client.GetTokenAsync(AuthCode(redirect), Vars(server.Address));

        Assert.StartsWith("access-", token.AccessToken);
        Assert.Equal(redirect, sentRedirect);
    }

    private static int FreePort(IPAddress address)
    {
        using TcpListener l = new(address, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    [Fact]
    public async Task NonInteractive_DoesNotOpenBrowser_AndExplains()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        DelegateBrowser browser = new(FollowAsync);
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), browser) { AllowInteractive = false };

        OAuth2Exception ex = await Assert.ThrowsAsync<OAuth2Exception>(() => client.GetTokenAsync(AuthCode(), Vars(server.Address)));
        Assert.Equal(0, browser.Opens);
        Assert.Contains("browser", ex.Message);
    }

    [Fact]
    public async Task Pipeline_On401_DropsCachedToken_AndRetriesOnce()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), new ThrowingBrowser());
        using HttpRequestExecutor executor = new();
        RequestPipeline pipeline = new(_ => executor, new ScriptRunner(), new OAuth2RequestAuthorizer(client));
        AuthSettings auth = new()
        {
            Type = AuthType.OAuth2,
            GrantType = OAuth2GrantType.ClientCredentials,
            TokenUrl = "{{base}}/token",
            ClientId = OAuth2TestServer.ClientId,
            ClientSecret = OAuth2TestServer.ClientSecret,
        };
        RequestExecutionContext Context() => new(new HttpRequestItem { Name = "api", Url = "{{base}}/api", Auth = auth.Clone() }, Vars(server.Address));

        RequestRunResult first = await pipeline.RunAsync(Context(), new Dictionary<string, string>());
        server.RevokeAllTokens(); // token cache vẫn còn hạn nhưng server đã huỷ
        RequestRunResult second = await pipeline.RunAsync(Context(), new Dictionary<string, string>());

        Assert.Equal(200, first.Result.StatusCode);
        Assert.Equal(200, second.Result.StatusCode);
        Assert.Equal(2, server.TokenRequests);
    }

    private sealed class Always401 : TqkRequestLab.Core.Interfaces.IRequestExecutor
    {
        public string Kind => "sse";

        public int Calls;

        public Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(new RequestResult { StatusCode = 401 });
        }
    }

    [Fact]
    public async Task Pipeline_On401_DoesNotRetryStreams()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), new ThrowingBrowser());
        Always401 executor = new();
        RequestPipeline pipeline = new(_ => executor, new ScriptRunner(), new OAuth2RequestAuthorizer(client));
        AuthSettings auth = new()
        {
            Type = AuthType.OAuth2,
            GrantType = OAuth2GrantType.ClientCredentials,
            TokenUrl = "{{base}}/token",
            ClientId = OAuth2TestServer.ClientId,
            ClientSecret = OAuth2TestServer.ClientSecret,
        };

        await pipeline.RunAsync(new RequestExecutionContext(new SseRequestItem { Name = "s", Url = "{{base}}/api", Auth = auth }, Vars(server.Address)), new Dictionary<string, string>());

        Assert.Equal(1, executor.Calls);
        Assert.Equal(1, server.TokenRequests);
    }
}
