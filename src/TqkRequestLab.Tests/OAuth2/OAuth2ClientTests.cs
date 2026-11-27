using TqkRequestLab.Automation.OAuth2;
using TqkRequestLab.Automation.OAuth2.Interfaces;
using TqkRequestLab.Automation.OAuth2.Models;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Protocols.Http;

namespace TqkRequestLab.Tests.OAuth2;

public class OAuth2ClientTests
{
    /// <summary>"Trình duyệt" của test: gọi URL và đi theo chuyển hướng tới listener loopback.</summary>
    private sealed class HttpBrowser : IBrowserLauncher
    {
        public Task? Navigation { get; private set; }
        public int Opens;

        public void Open(Uri uri)
        {
            Opens++;
            Navigation = Task.Run(async () =>
            {
                using HttpClient http = new();
                using HttpResponseMessage _ = await http.GetAsync(uri);
            });
        }
    }

    private static VariableResolver Vars(string address) => new([new Dictionary<string, string> { ["base"] = address }]);

    private static AuthSettings ClientCredentials() => new()
    {
        Type = AuthType.OAuth2,
        GrantType = OAuth2GrantType.ClientCredentials,
        TokenUrl = "{{base}}/token",
        ClientId = OAuth2TestServer.ClientId,
        ClientSecret = OAuth2TestServer.ClientSecret,
        Scope = "read write",
    };

    [Fact]
    public async Task ClientCredentials_GetsToken_AndReusesCachedToken()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), new HttpBrowser());

        OAuth2Token first = await client.GetTokenAsync(ClientCredentials(), Vars(server.Address));
        OAuth2Token second = await client.GetTokenAsync(ClientCredentials(), Vars(server.Address));

        Assert.StartsWith("access-", first.AccessToken);
        Assert.Equal(first.AccessToken, second.AccessToken);
        Assert.Equal(1, server.TokenRequests);
        Assert.Equal("read write", server.LastScope);
        Assert.True(File.Exists(dir.Combine(".trl", FileOAuth2TokenStore.DefaultFileName)));
        Assert.DoesNotContain(OAuth2TestServer.ClientSecret, File.ReadAllText(dir.Combine(".trl", FileOAuth2TokenStore.DefaultFileName)));
    }

    [Fact]
    public async Task ClientCredentials_WrongSecret_Throws()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), new HttpBrowser());
        AuthSettings auth = ClientCredentials();
        auth.ClientSecret = "wrong";

        OAuth2Exception ex = await Assert.ThrowsAsync<OAuth2Exception>(() => client.GetTokenAsync(auth, Vars(server.Address)));
        Assert.Contains("invalid_client", ex.Message);
    }

    [Fact]
    public async Task AuthorizationCode_WithPkce_ThroughLoopback_ThenRefreshWhenExpired()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        server.ExpiresIn = 10; // nhỏ hơn ExpirySkew nên lần sau coi là hết hạn ngay
        using TempDirectory dir = new();
        using HttpClient http = new();
        HttpBrowser browser = new();
        OAuth2Client client = new(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), browser);
        AuthSettings auth = new()
        {
            Type = AuthType.OAuth2,
            GrantType = OAuth2GrantType.AuthorizationCode,
            AuthorizationUrl = "{{base}}/authorize",
            TokenUrl = "{{base}}/token",
            ClientId = OAuth2TestServer.ClientId,
        };

        OAuth2Token token = await client.GetTokenAsync(auth, Vars(server.Address));
        await browser.Navigation!;
        Assert.NotNull(token.RefreshToken);

        OAuth2Token refreshed = await client.GetTokenAsync(auth, Vars(server.Address));
        Assert.NotEqual(token.AccessToken, refreshed.AccessToken);
        Assert.Equal(token.RefreshToken, refreshed.RefreshToken); // server không trả refresh mới thì giữ cái cũ
        Assert.Equal(["authorization_code", "refresh_token"], server.GrantTypes);
        Assert.Equal(1, browser.Opens);
    }

    [Fact]
    public async Task Authorizer_TurnsOAuth2IntoBearer_ForHttpExecutor()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        using HttpClient http = new();
        OAuth2RequestAuthorizer authorizer = new(new OAuth2Client(http, FileOAuth2TokenStore.ForWorkspace(dir.Path), new HttpBrowser()));
        RequestExecutionContext context = new(new HttpRequestItem { Name = "api", Url = "{{base}}/api", Auth = ClientCredentials() }, Vars(server.Address));

        await authorizer.AuthorizeAsync(context);
        using HttpRequestExecutor executor = new();
        RequestResult result = await executor.ExecuteAsync(context);

        Assert.Equal(200, result.StatusCode);
    }
}
