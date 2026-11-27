namespace TqkRequestLab.Protocols.Http.Sse.Models;

/// <summary>Một event Server-Sent Events đã ghép xong.</summary>
/// <param name="Event">Tên event (khoá <c>event</c>); null là <c>message</c> mặc định.</param>
/// <param name="Id">Khoá <c>id</c> của event, nếu có.</param>
/// <param name="Data">Các dòng <c>data</c> nối bằng <c>\n</c>.</param>
/// <param name="Retry">Khoá <c>retry</c> (mili giây), nếu có và hợp lệ.</param>
public record SseEvent(string? Event, string? Id, string Data, int? Retry)
{
    /// <summary>Dạng hiện trong log: các khoá có giá trị rồi tới data.</summary>
    public string Format()
    {
        List<string> lines = new();
        if (Event is not null) lines.Add("event: " + Event);
        if (Id is not null) lines.Add("id: " + Id);
        if (Retry is not null) lines.Add("retry: " + Retry);
        lines.Add(Data);
        return string.Join("\n", lines);
    }
}
