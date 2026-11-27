namespace TqkRequestLab.Core.Models;

/// <summary>Kết quả gửi một request.</summary>
public class RequestResult
{
    /// <summary>Mã trạng thái; null khi lỗi trước lúc có response (DNS, kết nối, huỷ...).</summary>
    public int? StatusCode { get; init; }

    public string? ReasonPhrase { get; init; }

    public IReadOnlyList<ResponseHeader> Headers { get; init; } = [];

    public byte[] Body { get; init; } = [];

    public string? ContentType { get; init; }

    /// <summary>Thời gian từ lúc gửi tới lúc nhận đủ header.</summary>
    public TimeSpan TimeToHeaders { get; init; }

    /// <summary>Thời gian từ lúc gửi tới lúc đọc xong body.</summary>
    public TimeSpan Elapsed { get; init; }

    /// <summary>Thông báo lỗi khi không gửi được.</summary>
    public string? Error { get; init; }

    /// <summary>Dòng đầu request đã gửi (sau khi thay biến), để hiển thị.</summary>
    public string? SentRequestLine { get; init; }

    /// <summary>Trailer của response (gRPC).</summary>
    public IReadOnlyList<ResponseHeader> Trailers { get; init; } = [];

    /// <summary>Log từng tin nhắn của stream; rỗng với request một lượt.</summary>
    public IReadOnlyList<StreamMessage> Messages { get; init; } = [];

    /// <summary>Nhãn trạng thái thay cho "mã + reason" của HTTP (vd <c>OK</c>, <c>NotFound</c> của gRPC).</summary>
    public string? StatusLabel { get; init; }

    private readonly bool? _isSuccess;

    /// <summary>Mặc định theo mã HTTP 2xx; giao thức khác tự đặt.</summary>
    public bool IsSuccess
    {
        get => _isSuccess ?? (Error is null && StatusCode is >= 200 and < 300);
        init => _isSuccess = value;
    }
}
