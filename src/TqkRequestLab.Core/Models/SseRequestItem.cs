namespace TqkRequestLab.Core.Models;

/// <summary>
/// Request Server-Sent Events: gửi như HTTP rồi đọc stream <c>text/event-stream</c>, mỗi event hiện ngay khi tới, tới lúc người dùng dừng
/// hoặc server đóng.
/// </summary>
/// <remarks>Đã cân nhắc gom Url/Headers/Auth với các loại HTTP khác; xem ghi chú ở <see cref="WebSocketRequestItem"/>.</remarks>
public class SseRequestItem : RequestItem
{
    public const string KindName = "sse";

    public override string Kind => KindName;

    public string Method { get; set; } = "GET";

    public string Url { get; set; } = string.Empty;

    public Dictionary<string, string> Headers { get; set; } = new();

    /// <summary>Body (vd POST JSON tới API stream); mặc định không có.</summary>
    public RequestBody Body { get; set; } = new();

    public AuthSettings Auth { get; set; } = new();

    public override RequestItem Clone() => new SseRequestItem
    {
        Name = Name,
        Order = Order,
        Variables = new(Variables),
        Scripts = Scripts.Clone(),
        Method = Method,
        Url = Url,
        Headers = new(Headers),
        Body = new RequestBody { Type = Body.Type, Content = Body.Content },
        Auth = Auth.Clone(),
    };

    /// <summary>Request HTTP tương đương (cùng method/url/header/body/auth) để dựng message hoặc xuất ra định dạng chỉ có HTTP.</summary>
    public HttpRequestItem ToHttpRequest() => new()
    {
        Name = Name,
        Order = Order,
        Variables = new(Variables),
        Scripts = Scripts.Clone(),
        Method = Method,
        Url = Url,
        Headers = new(Headers),
        Body = new RequestBody { Type = Body.Type, Content = Body.Content },
        Auth = Auth.Clone(),
    };
}
