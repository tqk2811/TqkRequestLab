using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TqkRequestLab.Tests.OAuth2;

/// <summary>
/// Server OAuth2 giả (Kestrel, cổng ngẫu nhiên): <c>/authorize</c> chuyển hướng ngay về redirect_uri kèm code,
/// <c>/token</c> cấp token cho client_credentials, authorization_code (kiểm PKCE S256) và refresh_token,
/// <c>/api</c> trả 200 khi Bearer đúng token đang cấp.
/// </summary>
public sealed class OAuth2TestServer : IAsyncDisposable
{
    public const string ClientId = "client-1";
    public const string ClientSecret = "secret-1";

    private readonly WebApplication _app;
    private readonly ConcurrentDictionary<string, string> _codeChallenges = new();
    private readonly ConcurrentDictionary<string, bool> _validTokens = new();
    private int _counter;

    private OAuth2TestServer(WebApplication app)
    {
        _app = app;
    }

    public string Address { get; private set; } = string.Empty;

    public int TokenRequests;

    /// <summary>expires_in trả về cho token mới.</summary>
    public int ExpiresIn { get; set; } = 3600;

    public List<string> GrantTypes { get; } = new();

    public string? LastScope { get; private set; }

    /// <summary>Thu hồi mọi access token đã cấp (giả lập server huỷ token trước hạn).</summary>
    public void RevokeAllTokens() => _validTokens.Clear();

    public static async Task<OAuth2TestServer> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        WebApplication app = builder.Build();
        OAuth2TestServer self = new(app);
        app.MapGet("/authorize", (HttpContext ctx) =>
        {
            var q = ctx.Request.Query;
            if (q["client_id"] != ClientId || q["code_challenge_method"] != "S256") return Results.BadRequest();
            string code = "code-" + Interlocked.Increment(ref self._counter);
            self._codeChallenges[code] = q["code_challenge"].ToString();
            return Results.Redirect($"{q["redirect_uri"]}?code={code}&state={Uri.EscapeDataString(q["state"].ToString())}");
        });
        // Lambda chỉ nhận HttpContext bị coi là RequestDelegate nên IResult phải tự Execute.
        app.MapPost("/token", async (HttpContext ctx) => await (await self.HandleTokenAsync(ctx)).ExecuteAsync(ctx));
        app.MapGet("/api", (HttpContext ctx) =>
        {
            string auth = ctx.Request.Headers.Authorization.ToString();
            return auth.StartsWith("Bearer ") && self._validTokens.ContainsKey(auth[7..]) ? Results.Text("ok") : Results.StatusCode(401);
        });
        await app.StartAsync();
        self.Address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return self;
    }

    private async Task<IResult> HandleTokenAsync(HttpContext ctx)
    {
        Interlocked.Increment(ref TokenRequests);
        IFormCollection form = await ctx.Request.ReadFormAsync();
        string grant = form["grant_type"].ToString();
        lock (GrantTypes) GrantTypes.Add(grant);
        LastScope = form["scope"].ToString();
        bool basicOk = ctx.Request.Headers.Authorization.ToString() == "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(ClientId + ":" + ClientSecret));
        bool publicOk = form["client_id"] == ClientId;
        switch (grant)
        {
            case "client_credentials" when basicOk:
                return Issue(withRefresh: false);
            case "authorization_code" when publicOk || basicOk:
                if (!_codeChallenges.TryRemove(form["code"].ToString(), out string? challenge)) return Error("invalid_grant");
                string expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString())))
                    .TrimEnd('=').Replace('+', '-').Replace('/', '_');
                return expected == challenge ? Issue(withRefresh: true) : Error("invalid_grant");
            case "refresh_token" when form["refresh_token"].ToString().StartsWith("refresh-"):
                return Issue(withRefresh: false);
            default:
                return Error("invalid_client");
        }
    }

    private IResult Issue(bool withRefresh)
    {
        int n = Interlocked.Increment(ref _counter);
        string token = "access-" + n;
        _validTokens[token] = true;
        Dictionary<string, object> body = new() { ["access_token"] = token, ["token_type"] = "Bearer", ["expires_in"] = ExpiresIn };
        if (withRefresh) body["refresh_token"] = "refresh-" + n;
        return Results.Json(body);
    }

    private static IResult Error(string code) => Results.Json(new Dictionary<string, string> { ["error"] = code }, statusCode: 400);

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
