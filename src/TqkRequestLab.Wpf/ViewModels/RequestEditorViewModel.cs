using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Bản sửa của một request HTTP.</summary>
public partial class RequestEditorViewModel : HttpAuthEditorBase
{
    public static IReadOnlyList<string> Methods { get; } = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];
    public static IReadOnlyList<AuthType> AuthTypes { get; } = Enum.GetValues<AuthType>();
    public static IReadOnlyList<BodyType> BodyTypes { get; } = Enum.GetValues<BodyType>();
    public static IReadOnlyList<OAuth2GrantType> GrantTypes { get; } = Enum.GetValues<OAuth2GrantType>();
    public static IReadOnlyList<ApiKeyLocation> ApiKeyLocations { get; } = Enum.GetValues<ApiKeyLocation>();

    public RequestEditorViewModel(RequestNodeViewModel node)
        : base(node)
    {
        LoadFromModel();
    }

    public HttpRequestItem Model => (HttpRequestItem)RequestModel;

    /// <summary>View dùng chung với SSE; HTTP thì luôn false.</summary>
    public bool IsSse => false;

    [ObservableProperty] private string _method = "GET";
    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private BodyType _bodyType;
    [ObservableProperty] private string _bodyText = string.Empty;

    protected override void LoadCore()
    {
        HttpRequestItem m = Model;
        Method = m.Method;
        Url = m.Url;
        BodyType = m.Body.Type;
        BodyText = m.Body.Content ?? string.Empty;
        LoadHeadersAndAuth(m.Headers, m.Auth);
    }

    protected override void ApplyCore()
    {
        HttpRequestItem m = Model;
        m.Method = string.IsNullOrWhiteSpace(Method) ? "GET" : Method.Trim().ToUpperInvariant();
        m.Url = Url;
        m.Body = new RequestBody { Type = BodyType, Content = string.IsNullOrEmpty(BodyText) ? null : BodyText };
        m.Auth = ReadAuth();
        m.Headers = ReadRows(Headers);
    }
}
