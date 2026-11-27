using TqkRequestLab.Automation.OAuth2.Models;

namespace TqkRequestLab.Automation.OAuth2.Interfaces;

/// <summary>Nơi giữ token theo khoá cấu hình (token url + client + scope).</summary>
public interface IOAuth2TokenStore
{
    OAuth2Token? Get(string key);

    /// <param name="token">null thì xoá.</param>
    void Set(string key, OAuth2Token? token);
}
