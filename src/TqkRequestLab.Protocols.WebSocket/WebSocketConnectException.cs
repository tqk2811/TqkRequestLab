namespace TqkRequestLab.Protocols.WebSocket;

/// <summary>Không mở được kết nối WebSocket.</summary>
public class WebSocketConnectException : Exception
{
    public WebSocketConnectException(string message, int? statusCode)
        : base(message)
    {
        StatusCode = statusCode;
    }

    /// <summary>Mã HTTP server trả lúc từ chối bắt tay, nếu có.</summary>
    public int? StatusCode { get; }
}
