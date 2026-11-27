namespace TqkRequestLab.Automation.OAuth2.Models;

/// <summary>Token OAuth2 đã nhận, lưu trong <c>.trl/oauth2-tokens.json</c> (không vào git).</summary>
public class OAuth2Token
{
    public required string AccessToken { get; set; }

    public string? RefreshToken { get; set; }

    public string? TokenType { get; set; }

    /// <summary>null khi server không trả <c>expires_in</c>: coi như còn hạn tới khi server từ chối.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>Hết hạn, hoặc sắp hết trong <paramref name="skew"/>.</summary>
    public bool IsExpired(DateTimeOffset now, TimeSpan skew) => ExpiresAt is { } at && at - skew <= now;
}
