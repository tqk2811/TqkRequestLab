namespace TqkRequestLab.Core.Models;

/// <summary>Script JS của một request; lưu trong file request ở khoá <c>scripts</c> (literal block).</summary>
public class RequestScripts
{
    /// <summary>Chạy trước khi gửi: đọc/sửa <c>trl.request</c>, đặt biến.</summary>
    public string? PreRequest { get; set; }

    /// <summary>Chạy sau khi nhận response: <c>trl.test</c>, <c>trl.expect</c>.</summary>
    public string? Test { get; set; }

    public bool IsEmpty => string.IsNullOrWhiteSpace(PreRequest) && string.IsNullOrWhiteSpace(Test);

    public RequestScripts Clone() => new() { PreRequest = PreRequest, Test = Test };
}
