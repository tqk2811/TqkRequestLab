using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Bản sửa của request SSE. Cùng tên property với <see cref="RequestEditorViewModel"/> để dùng chung <c>Views/HttpEditorView</c>;
/// gửi thì event hiện trực tiếp ở tab Stream, nút Cancel là dừng stream.
/// </summary>
public partial class SseRequestEditorViewModel : HttpAuthEditorBase
{
    public SseRequestEditorViewModel(RequestNodeViewModel node)
        : base(node)
    {
        LoadFromModel();
    }

    public SseRequestItem Model => (SseRequestItem)RequestModel;

    /// <summary>View dùng để ẩn Copy as cURL và hiện gợi ý stream.</summary>
    public bool IsSse => true;

    [ObservableProperty] private string _method = "GET";
    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private BodyType _bodyType;
    [ObservableProperty] private string _bodyText = string.Empty;

    protected override void LoadCore()
    {
        SseRequestItem m = Model;
        Method = m.Method;
        Url = m.Url;
        BodyType = m.Body.Type;
        BodyText = m.Body.Content ?? string.Empty;
        LoadHeadersAndAuth(m.Headers, m.Auth);
    }

    protected override void ApplyCore()
    {
        SseRequestItem m = Model;
        m.Method = string.IsNullOrWhiteSpace(Method) ? "GET" : Method.Trim().ToUpperInvariant();
        m.Url = Url;
        m.Body = new RequestBody { Type = BodyType, Content = string.IsNullOrEmpty(BodyText) ? null : BodyText };
        m.Auth = ReadAuth();
        m.Headers = ReadRows(Headers);
    }
}
