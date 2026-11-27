using TqkRequestLab.Automation.Helpers;
using TqkRequestLab.Automation.OAuth2.Models;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Automation.OAuth2;

/// <summary>
/// Đổi auth OAuth2 của request đã gộp kế thừa thành Bearer với access token thật, để mọi executor
/// (HTTP, GraphQL, SSE, WebSocket) gửi được mà không phải biết OAuth2.
/// </summary>
public class OAuth2RequestAuthorizer
{
    private readonly OAuth2Client _client;

    public OAuth2RequestAuthorizer(OAuth2Client client)
    {
        _client = client;
    }

    /// <summary>Sửa tại chỗ <see cref="RequestExecutionContext.Request"/> (vốn là bản sao). Kind không dùng OAuth2 thì bỏ qua.</summary>
    /// <returns>Thông tin để <see cref="RenewAsync"/> khi server trả 401; null nếu request không dùng OAuth2.</returns>
    /// <exception cref="OAuth2Exception">Không lấy được token.</exception>
    public async Task<OAuth2Authorization?> AuthorizeAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
    {
        AuthSettings? auth = RequestAuthHelper.GetAuth(context.Request);
        if (auth is null || auth.Type != AuthType.OAuth2) return null;
        AuthSettings original = auth.Clone();
        OAuth2Token token = await _client.GetTokenAsync(original, context.Variables, cancellationToken: cancellationToken);
        Apply(auth, token);
        return new OAuth2Authorization(original, token.AccessToken);
    }

    /// <summary>Server từ chối token cũ (401): bỏ token đó, refresh hoặc xin mới rồi gắn lại vào request.</summary>
    /// <exception cref="OAuth2Exception">Không lấy được token.</exception>
    public async Task<OAuth2Authorization> RenewAsync(RequestExecutionContext context, OAuth2Authorization previous, CancellationToken cancellationToken = default)
    {
        AuthSettings auth = RequestAuthHelper.GetAuth(context.Request) ?? throw new InvalidOperationException("Request has no auth.");
        OAuth2Token token = await _client.RenewTokenAsync(previous.Auth, context.Variables, previous.AccessToken, cancellationToken);
        Apply(auth, token);
        return previous with { AccessToken = token.AccessToken };
    }

    private static void Apply(AuthSettings auth, OAuth2Token token)
    {
        // Executor còn thay biến trên Token; token chứa "{{" có thể bị hiểu nhầm là biến.
        if (token.AccessToken.Contains("{{", StringComparison.Ordinal))
            throw new OAuth2Exception("Access token contains '{{', which is not supported.");
        auth.Type = AuthType.Bearer;
        auth.Token = token.AccessToken;
    }
}
