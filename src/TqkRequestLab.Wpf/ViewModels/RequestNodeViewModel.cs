using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

public class RequestNodeViewModel : TreeNodeViewModel
{
    public RequestNodeViewModel(WorkspaceRequest request)
    {
        Request = request;
    }

    public WorkspaceRequest Request { get; }

    public override string DisplayName => Request.Request.Name;

    public string Method => Request.Request switch
    {
        HttpRequestItem http => http.Method,
        WebSocketRequestItem => "WS",
        GraphQlRequestItem => "GQL",
        _ => Request.Request.Kind.ToUpperInvariant(),
    };

    public override string Path => Request.FilePath;

    /// <summary>Báo cây vẽ lại tên/method sau khi lưu.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Method));
    }
}
