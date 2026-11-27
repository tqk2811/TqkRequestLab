using TqkRequestLab.Core.Enums;

namespace TqkRequestLab.Core.Models;

/// <summary>
/// Request WebSocket: địa chỉ <c>ws://</c>/<c>wss://</c>, header và auth cho lượt bắt tay, subprotocol,
/// và một tin nhắn soạn sẵn để gửi sau khi kết nối.
/// </summary>
/// <remarks>
/// Url/Headers/Auth giống <see cref="HttpRequestItem"/>, <see cref="SseRequestItem"/>, <see cref="GraphQlRequestItem"/>.
/// Đã cân nhắc gom thành lớp cha chung; tạm giữ riêng để kiểm <c>is HttpRequestItem</c> ở importer/exporter không vô tình nhận các loại này.
/// </remarks>
public class WebSocketRequestItem : RequestItem
{
    public const string KindName = "websocket";

    public override string Kind => KindName;

    public string Url { get; set; } = string.Empty;

    /// <summary>Header gửi kèm lượt bắt tay.</summary>
    public Dictionary<string, string> Headers { get; set; } = new();

    public AuthSettings Auth { get; set; } = new();

    /// <summary>Subprotocol đề nghị server (header <c>Sec-WebSocket-Protocol</c>), theo thứ tự ưu tiên.</summary>
    public List<string> Subprotocols { get; set; } = new();

    public WebSocketPayloadType MessageType { get; set; } = WebSocketPayloadType.Text;

    /// <summary>Tin nhắn soạn sẵn; với <see cref="WebSocketPayloadType.Binary"/> là chuỗi base64.</summary>
    public string Message { get; set; } = string.Empty;

    public override RequestItem Clone() => new WebSocketRequestItem
    {
        Name = Name,
        Order = Order,
        Variables = new(Variables),
        Scripts = Scripts.Clone(),
        Url = Url,
        Headers = new(Headers),
        Auth = Auth.Clone(),
        Subprotocols = new(Subprotocols),
        MessageType = MessageType,
        Message = Message,
    };
}
