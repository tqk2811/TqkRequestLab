using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Phần chung của editor có bảng header và auth kiểu HTTP (HTTP, SSE, GraphQL, WebSocket); view dùng chung
/// <c>Views/HeadersGrid</c> và <c>Views/AuthPanel</c>.
/// </summary>
public abstract partial class HttpAuthEditorBase : RequestEditorBase
{
    protected HttpAuthEditorBase(RequestNodeViewModel node)
        : base(node)
    {
        TrackRows(Headers);
    }

    public ObservableCollection<KeyValueRowViewModel> Headers { get; } = new();

    [ObservableProperty] private AuthType _authType;
    [ObservableProperty] private string _username = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _token = string.Empty;
    [ObservableProperty] private string _apiKeyName = string.Empty;
    [ObservableProperty] private string _apiKeyValue = string.Empty;
    [ObservableProperty] private ApiKeyLocation _apiKeyIn;
    [ObservableProperty] private OAuth2GrantType _grantType;
    [ObservableProperty] private string _tokenUrl = string.Empty;
    [ObservableProperty] private string _authorizationUrl = string.Empty;
    [ObservableProperty] private string _clientId = string.Empty;
    [ObservableProperty] private string _clientSecret = string.Empty;
    [ObservableProperty] private string _scope = string.Empty;
    [ObservableProperty] private string _redirectUri = string.Empty;

    /// <summary>Trạng thái token OAuth2 hiện ở panel auth (không lưu).</summary>
    [ObservableProperty] private string _oAuthStatus = string.Empty;

    public bool IsBasic => AuthType == AuthType.Basic;
    public bool IsBearer => AuthType == AuthType.Bearer;
    public bool IsApiKey => AuthType == AuthType.ApiKey;
    public bool IsOAuth2 => AuthType == AuthType.OAuth2;
    public bool IsAuthorizationCode => IsOAuth2 && GrantType == OAuth2GrantType.AuthorizationCode;

    protected void LoadHeadersAndAuth(Dictionary<string, string> headers, AuthSettings auth)
    {
        AuthType = auth.Type;
        Username = auth.Username ?? string.Empty;
        Password = auth.Password ?? string.Empty;
        Token = auth.Token ?? string.Empty;
        ApiKeyName = auth.Key ?? string.Empty;
        ApiKeyValue = auth.Value ?? string.Empty;
        ApiKeyIn = auth.In;
        GrantType = auth.GrantType;
        TokenUrl = auth.TokenUrl ?? string.Empty;
        AuthorizationUrl = auth.AuthorizationUrl ?? string.Empty;
        ClientId = auth.ClientId ?? string.Empty;
        ClientSecret = auth.ClientSecret ?? string.Empty;
        Scope = auth.Scope ?? string.Empty;
        RedirectUri = auth.RedirectUri ?? string.Empty;
        FillRows(Headers, headers);
    }

    protected AuthSettings ReadAuth() => new()
    {
        Type = AuthType,
        Username = NullIfEmpty(Username),
        Password = NullIfEmpty(Password),
        Token = NullIfEmpty(Token),
        Key = NullIfEmpty(ApiKeyName),
        Value = NullIfEmpty(ApiKeyValue),
        In = ApiKeyIn,
        GrantType = GrantType,
        TokenUrl = NullIfEmpty(TokenUrl),
        AuthorizationUrl = NullIfEmpty(AuthorizationUrl),
        ClientId = NullIfEmpty(ClientId),
        ClientSecret = NullIfEmpty(ClientSecret),
        Scope = NullIfEmpty(Scope),
        RedirectUri = NullIfEmpty(RedirectUri),
    };

    protected override bool IsTransientProperty(string? name) => name is nameof(IsBasic) or nameof(IsBearer) or nameof(IsApiKey)
        or nameof(IsOAuth2) or nameof(IsAuthorizationCode) or nameof(OAuthStatus);

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(AuthType))
        {
            OnPropertyChanged(nameof(IsBasic));
            OnPropertyChanged(nameof(IsBearer));
            OnPropertyChanged(nameof(IsApiKey));
            OnPropertyChanged(nameof(IsOAuth2));
        }
        if (e.PropertyName is nameof(AuthType) or nameof(GrantType)) OnPropertyChanged(nameof(IsAuthorizationCode));
    }
}
