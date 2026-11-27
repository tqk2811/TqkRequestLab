using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TqkRequestLab.Automation.OAuth2.Interfaces;
using TqkRequestLab.Automation.OAuth2.Models;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Automation.OAuth2;

/// <summary>
/// Lấy access token OAuth2 cho một cấu hình <see cref="AuthSettings"/> kiểu <see cref="AuthType.OAuth2"/>:
/// dùng token đã lưu nếu còn hạn, hết hạn thì refresh, không được thì xin token mới
/// (client credentials, hoặc authorization code + PKCE qua trình duyệt hệ thống và redirect loopback).
/// Không sở hữu <see cref="HttpClient"/> nhận vào (không dispose).
/// </summary>
public class OAuth2Client
{
    /// <summary>Coi token sắp hết hạn trong khoảng này là đã hết, để request không hỏng giữa đường.</summary>
    public static readonly TimeSpan ExpirySkew = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly IOAuth2TokenStore _store;
    private readonly IBrowserLauncher _browser;
    private readonly TimeProvider _time;

    public OAuth2Client(HttpClient http, IOAuth2TokenStore store, IBrowserLauncher browser, TimeProvider? time = null)
    {
        _http = http;
        _store = store;
        _browser = browser;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Thời gian chờ người dùng đăng nhập xong trong trình duyệt.</summary>
    public TimeSpan AuthorizationTimeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// false thì không bao giờ mở trình duyệt (CLI/CI): authorization code mà không còn token/refresh token dùng được
    /// thì ném <see cref="OAuth2Exception"/> thay vì chờ đăng nhập.
    /// </summary>
    public bool AllowInteractive { get; set; } = true;

    /// <summary>Thời gian chờ trình duyệt gửi xong request redirect trên một kết nối (kết nối treo không chặn kết nối sau).</summary>
    public TimeSpan RedirectReadTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <exception cref="OAuth2Exception">Mọi lỗi lấy token (mạng, timeout, URL sai, không mở được trình duyệt...).</exception>
    /// <exception cref="OperationCanceledException">Chỉ khi <paramref name="cancellationToken"/> bị huỷ.</exception>
    public Task<OAuth2Token> GetTokenAsync(AuthSettings auth, IVariableResolver variables, bool forceNew = false,
        CancellationToken cancellationToken = default)
        => WrapErrorsAsync(() => GetTokenCoreAsync(Resolve(auth, variables), forceNew, null, cancellationToken), cancellationToken);

    /// <summary>
    /// Server trả 401 với <paramref name="rejectedAccessToken"/>: bỏ token đó (dù chưa hết hạn), refresh hoặc xin mới.
    /// Nếu trong lúc đó đã có token khác được lưu (app/CLI khác vừa đổi) thì dùng luôn token đó.
    /// </summary>
    public Task<OAuth2Token> RenewTokenAsync(AuthSettings auth, IVariableResolver variables, string rejectedAccessToken,
        CancellationToken cancellationToken = default)
        => WrapErrorsAsync(() => GetTokenCoreAsync(Resolve(auth, variables), false, rejectedAccessToken, cancellationToken), cancellationToken);

    /// <summary>Gom mọi lỗi không phải huỷ của người gọi thành <see cref="OAuth2Exception"/> để UI/runner chỉ phải bắt một loại.</summary>
    private static async Task<OAuth2Token> WrapErrorsAsync(Func<Task<OAuth2Token>> action, CancellationToken cancellationToken)
    {
        try
        {
            return await action();
        }
        catch (OAuth2Exception)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            // HttpClient.Timeout ném TaskCanceledException dù người gọi không huỷ.
            throw new OAuth2Exception("OAuth2 request timed out.", ex);
        }
        catch (ArgumentException ex) when (ex.ParamName == "auth")
        {
            throw;
        }
        catch (Exception ex)
        {
            // UriFormatException (URL sai), SocketException (cổng redirect bận), Win32Exception (không mở được trình duyệt)...
            throw new OAuth2Exception(ex.Message, ex);
        }
    }

    private async Task<OAuth2Token> GetTokenCoreAsync(ResolvedConfig config, bool forceNew, string? rejectedAccessToken,
        CancellationToken cancellationToken)
    {
        OAuth2Token? cached = forceNew ? null : _store.Get(config.Key);
        if (cached is not null && cached.AccessToken != rejectedAccessToken && !cached.IsExpired(_time.GetUtcNow(), ExpirySkew)) return cached;

        if (cached?.RefreshToken is { Length: > 0 } refresh)
        {
            try
            {
                OAuth2Token refreshed = await RequestTokenAsync(config, new()
                {
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = refresh,
                }, cancellationToken);
                refreshed.RefreshToken ??= refresh;
                _store.Set(config.Key, refreshed);
                return refreshed;
            }
            catch (OAuth2Exception)
            {
                // Refresh token bị thu hồi/hết hạn: xin lại từ đầu.
            }
        }

        OAuth2Token token = config.GrantType switch
        {
            OAuth2GrantType.ClientCredentials => await RequestTokenAsync(config, new() { ["grant_type"] = "client_credentials" }, cancellationToken),
            OAuth2GrantType.AuthorizationCode => await AuthorizationCodeAsync(config, cancellationToken),
            _ => throw new OAuth2Exception($"Unknown OAuth2 grant type '{config.GrantType}'."),
        };
        _store.Set(config.Key, token);
        return token;
    }

    /// <summary>Xoá token đã lưu của cấu hình này.</summary>
    public void ClearToken(AuthSettings auth, IVariableResolver variables) => _store.Set(Resolve(auth, variables).Key, null);

    /// <summary>Token đã lưu (có thể đã hết hạn), để hiển thị.</summary>
    public OAuth2Token? GetCachedToken(AuthSettings auth, IVariableResolver variables) => _store.Get(Resolve(auth, variables).Key);

    private async Task<OAuth2Token> AuthorizationCodeAsync(ResolvedConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(config.AuthorizationUrl))
            throw new OAuth2Exception("OAuth2 authorization URL is empty.");
        if (!AllowInteractive)
            throw new OAuth2Exception("Authorization code sign-in needs a browser, which is disabled here. "
                + "Get a token in the app first (it is saved in .trl/oauth2-tokens.json), or allow interactive sign-in.");

        string verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string state = Base64Url(RandomNumberGenerator.GetBytes(16));

        using LoopbackRedirectListener listener = new(config.RedirectUri, state, RedirectReadTimeout);
        Dictionary<string, string?> query = new()
        {
            ["response_type"] = "code",
            ["client_id"] = config.ClientId,
            ["redirect_uri"] = listener.RedirectUri,
            ["scope"] = config.Scope,
            ["state"] = state,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
        };
        string separator = config.AuthorizationUrl.Contains('?') ? "&" : "?";
        Uri authorizeUri = new(config.AuthorizationUrl + separator + string.Join("&", query
            .Where(x => !string.IsNullOrEmpty(x.Value))
            .Select(x => Uri.EscapeDataString(x.Key) + "=" + Uri.EscapeDataString(x.Value!))));

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(AuthorizationTimeout);
        Task<IReadOnlyDictionary<string, string>> wait = listener.WaitAsync(timeout.Token);
        _browser.Open(authorizeUri);

        IReadOnlyDictionary<string, string> callback;
        try
        {
            callback = await wait;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OAuth2Exception("Timed out waiting for the browser sign-in.");
        }

        if (callback.TryGetValue("error", out string? error))
            throw new OAuth2Exception("Authorization failed: " + error + (callback.TryGetValue("error_description", out string? d) ? " - " + d : ""));
        if (!callback.TryGetValue("state", out string? returnedState) || returnedState != state)
            throw new OAuth2Exception("Authorization response has a wrong state.");
        if (!callback.TryGetValue("code", out string? code) || string.IsNullOrEmpty(code))
            throw new OAuth2Exception("Authorization response has no code.");

        return await RequestTokenAsync(config, new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = listener.RedirectUri,
            ["code_verifier"] = verifier,
        }, cancellationToken);
    }

    private async Task<OAuth2Token> RequestTokenAsync(ResolvedConfig config, Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(config.TokenUrl)) throw new OAuth2Exception("OAuth2 token URL is empty.");
        if (!string.IsNullOrEmpty(config.Scope) && form["grant_type"] != "authorization_code") form["scope"] = config.Scope;
        using HttpRequestMessage message = new(HttpMethod.Post, config.TokenUrl);
        if (!string.IsNullOrEmpty(config.ClientSecret))
        {
            // RFC 6749 2.3.1: client_secret_basic, tên/mật khẩu được form-urlencode trước.
            string raw = Uri.EscapeDataString(config.ClientId) + ":" + Uri.EscapeDataString(config.ClientSecret);
            message.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)));
        }
        else
        {
            form["client_id"] = config.ClientId;
        }
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        message.Content = new FormUrlEncodedContent(form);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(message, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new OAuth2Exception("Token request failed: " + ex.Message, ex);
        }
        using (response)
        {
            string text = await response.Content.ReadAsStringAsync(cancellationToken);
            JsonElement json;
            try
            {
                json = JsonDocument.Parse(text).RootElement;
            }
            catch (JsonException)
            {
                throw new OAuth2Exception($"Token endpoint returned {(int)response.StatusCode} with a non-JSON body.");
            }
            if (!response.IsSuccessStatusCode || !json.TryGetProperty("access_token", out JsonElement access) || access.ValueKind != JsonValueKind.String)
            {
                string reason = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("error", out JsonElement e) ? e.ToString() : ((int)response.StatusCode).ToString();
                throw new OAuth2Exception("Token endpoint rejected the request: " + reason);
            }
            return new OAuth2Token
            {
                AccessToken = access.GetString()!,
                RefreshToken = json.TryGetProperty("refresh_token", out JsonElement r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null,
                TokenType = json.TryGetProperty("token_type", out JsonElement t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null,
                ExpiresAt = json.TryGetProperty("expires_in", out JsonElement exp) && TryGetSeconds(exp, out double seconds)
                    ? _time.GetUtcNow().AddSeconds(seconds)
                    : null,
            };
        }
    }

    private static bool TryGetSeconds(JsonElement element, out double seconds)
    {
        seconds = 0;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDouble(out seconds),
            JsonValueKind.String => double.TryParse(element.GetString(), System.Globalization.CultureInfo.InvariantCulture, out seconds),
            _ => false,
        };
    }

    private static ResolvedConfig Resolve(AuthSettings auth, IVariableResolver variables)
    {
        if (auth.Type != AuthType.OAuth2) throw new ArgumentException("Auth type is not OAuth2.", nameof(auth));
        ResolvedConfig config = new(
            auth.GrantType,
            variables.Resolve(auth.TokenUrl).Trim(),
            variables.Resolve(auth.AuthorizationUrl).Trim(),
            variables.Resolve(auth.ClientId),
            variables.Resolve(auth.ClientSecret),
            variables.Resolve(auth.Scope).Trim(),
            string.IsNullOrWhiteSpace(auth.RedirectUri) ? null : variables.Resolve(auth.RedirectUri).Trim());
        if (string.IsNullOrEmpty(config.ClientId)) throw new OAuth2Exception("OAuth2 client ID is empty.");
        return config;
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record ResolvedConfig(OAuth2GrantType GrantType, string TokenUrl, string AuthorizationUrl, string ClientId,
        string ClientSecret, string Scope, string? RedirectUri)
    {
        /// <summary>Khoá lưu token; không chứa secret ở dạng rõ.</summary>
        public string Key => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join("\n", GrantType, TokenUrl, AuthorizationUrl, ClientId, Scope))))[..32].ToLowerInvariant();
    }
}
