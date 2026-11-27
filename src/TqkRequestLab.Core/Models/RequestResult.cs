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

    public bool IsSuccess => Error is null && StatusCode is >= 200 and < 300;
}
