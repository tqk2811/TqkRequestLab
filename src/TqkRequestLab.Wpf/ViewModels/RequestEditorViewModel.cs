using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Bản sửa của một request HTTP. Sửa trên field riêng, chỉ ghi vào model khi <see cref="ApplyToModel"/> (lúc lưu/gửi),
/// để nạp lại từ đĩa không làm mất chỗ đang gõ dở.
/// </summary>
public partial class RequestEditorViewModel : ObservableObject
{
    public static IReadOnlyList<string> Methods { get; } = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];
    public static IReadOnlyList<AuthType> AuthTypes { get; } = Enum.GetValues<AuthType>();
    public static IReadOnlyList<BodyType> BodyTypes { get; } = Enum.GetValues<BodyType>();
    public static IReadOnlyList<ApiKeyLocation> ApiKeyLocations { get; } = Enum.GetValues<ApiKeyLocation>();

    private bool _loading;

    public RequestEditorViewModel(RequestNodeViewModel node)
    {
        Node = node;
        Headers.CollectionChanged += OnHeadersChanged;
        LoadFromModel();
    }

    public RequestNodeViewModel Node { get; }

    public HttpRequestItem Model => (HttpRequestItem)Node.Request.Request;

    public ObservableCollection<KeyValueRowViewModel> Headers { get; } = new();

    [ObservableProperty] private string _name = string.Empty;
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
    [ObservableProperty] private bool _isDirty;

    public bool IsBasic => AuthType == AuthType.Basic;
    public bool IsBearer => AuthType == AuthType.Bearer;
    public bool IsApiKey => AuthType == AuthType.ApiKey;

    public void LoadFromModel()
    {
        _loading = true;
        try
        {
            HttpRequestItem m = Model;
            Name = m.Name;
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
            foreach (KeyValueRowViewModel row in Headers) row.PropertyChanged -= OnRowChanged;
            Headers.Clear();
            foreach ((string k, string v) in m.Headers) Headers.Add(new KeyValueRowViewModel { Key = k, Value = v });
            IsDirty = false;
        }
        finally
        {
            _loading = false;
        }
    }

    public void ApplyToModel()
    {
        HttpRequestItem m = Model;
        m.Name = string.IsNullOrWhiteSpace(Name) ? m.Name : Name.Trim();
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
        Dictionary<string, string> headers = new();
        foreach (KeyValueRowViewModel row in Headers)
            if (!string.IsNullOrWhiteSpace(row.Key)) headers[row.Key.Trim()] = row.Value ?? string.Empty;
        m.Headers = headers;
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(AuthType))
        {
            OnPropertyChanged(nameof(IsBasic));
            OnPropertyChanged(nameof(IsBearer));
            OnPropertyChanged(nameof(IsApiKey));
        }
        if (!_loading && e.PropertyName is not (nameof(IsDirty) or nameof(IsBasic) or nameof(IsBearer) or nameof(IsApiKey)))
            IsDirty = true;
    }

    private void OnHeadersChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (KeyValueRowViewModel row in e.NewItems) row.PropertyChanged += OnRowChanged;
        if (e.OldItems is not null)
            foreach (KeyValueRowViewModel row in e.OldItems) row.PropertyChanged -= OnRowChanged;
        if (!_loading) IsDirty = true;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_loading) IsDirty = true;
    }
}
