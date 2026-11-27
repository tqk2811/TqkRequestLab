namespace TqkRequestLab.Core.Enums;

/// <summary>Kiểu tin nhắn soạn sẵn của request WebSocket.</summary>
public enum WebSocketPayloadType
{
    /// <summary>Tin văn bản UTF-8.</summary>
    Text,

    /// <summary>Tin nhị phân; nội dung soạn dưới dạng base64.</summary>
    Binary,
}
