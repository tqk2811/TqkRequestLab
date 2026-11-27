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

    public bool IsBasic => AuthType == AuthType.Basic;
    public bool IsBearer => AuthType == AuthType.Bearer;
    public bool IsApiKey => AuthType == AuthType.ApiKey;

    protected void LoadHeadersAndAuth(Dictionary<string, string> headers, AuthSettings auth)
    {
        AuthType = auth.Type;
        Username = auth.Username ?? string.Empty;
        Password = auth.Password ?? string.Empty;
        Token = auth.Token ?? string.Empty;
        ApiKeyName = auth.Key ?? string.Empty;
        ApiKeyValue = auth.Value ?? string.Empty;
        ApiKeyIn = auth.In;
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
    };

    protected override bool IsTransientProperty(string? name) => name is nameof(IsBasic) or nameof(IsBearer) or nameof(IsApiKey);

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(AuthType))
        {
            OnPropertyChanged(nameof(IsBasic));
            OnPropertyChanged(nameof(IsBearer));
            OnPropertyChanged(nameof(IsApiKey));
        }
    }
}
