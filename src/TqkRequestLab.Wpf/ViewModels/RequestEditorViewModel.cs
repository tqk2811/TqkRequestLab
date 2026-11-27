using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Bản sửa của một request HTTP.</summary>
public partial class RequestEditorViewModel : RequestEditorBase
{
    public static IReadOnlyList<string> Methods { get; } = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];
    public static IReadOnlyList<AuthType> AuthTypes { get; } = Enum.GetValues<AuthType>();
    public static IReadOnlyList<BodyType> BodyTypes { get; } = Enum.GetValues<BodyType>();
    public static IReadOnlyList<ApiKeyLocation> ApiKeyLocations { get; } = Enum.GetValues<ApiKeyLocation>();

    public RequestEditorViewModel(RequestNodeViewModel node)
        : base(node)
    {
        TrackRows(Headers);
        LoadFromModel();
    }

    public HttpRequestItem Model => (HttpRequestItem)RequestModel;

    public ObservableCollection<KeyValueRowViewModel> Headers { get; } = new();

    [ObservableProperty] private string _method = "GET";
    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private BodyType _bodyType;
    [ObservableProperty] private string _bodyText = string.Empty;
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

    protected override void LoadCore()
    {
        HttpRequestItem m = Model;
        Method = m.Method;
        Url = m.Url;
        BodyType = m.Body.Type;
        BodyText = m.Body.Content ?? string.Empty;
        AuthType = m.Auth.Type;
        Username = m.Auth.Username ?? string.Empty;
        Password = m.Auth.Password ?? string.Empty;
        Token = m.Auth.Token ?? string.Empty;
        ApiKeyName = m.Auth.Key ?? string.Empty;
        ApiKeyValue = m.Auth.Value ?? string.Empty;
        ApiKeyIn = m.Auth.In;
        FillRows(Headers, m.Headers);
    }

    protected override void ApplyCore()
    {
        HttpRequestItem m = Model;
        m.Method = string.IsNullOrWhiteSpace(Method) ? "GET" : Method.Trim().ToUpperInvariant();
        m.Url = Url;
        m.Body = new RequestBody { Type = BodyType, Content = string.IsNullOrEmpty(BodyText) ? null : BodyText };
        m.Auth = new AuthSettings
        {
            Type = AuthType,
            Username = NullIfEmpty(Username),
            Password = NullIfEmpty(Password),
            Token = NullIfEmpty(Token),
            Key = NullIfEmpty(ApiKeyName),
            Value = NullIfEmpty(ApiKeyValue),
            In = ApiKeyIn,
        };
        m.Headers = ReadRows(Headers);
    }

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
