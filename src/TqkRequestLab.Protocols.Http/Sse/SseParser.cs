using TqkRequestLab.Protocols.Http.Sse.Models;
using System.Text;

namespace TqkRequestLab.Protocols.Http.Sse;

/// <summary>
/// Bộ ghép event theo đặc tả HTML "event stream interpretation": nhận từng dòng (đã bỏ ký tự xuống dòng),
/// dòng trống thì phát event; dòng bắt đầu bằng <c>:</c> là comment; khoá lạ bị bỏ qua.
/// Có trạng thái, mỗi stream một đối tượng. Id cuối (last event ID) giữ qua các event như đặc tả, tới khi có dòng <c>id</c> mới.
/// </summary>
public class SseParser
{
    private readonly StringBuilder _data = new();
    private bool _hasData;
    private string? _event;
    private string? _id;
    private bool _hasId;
    private int? _retry;

    /// <returns>Event vừa ghép xong khi gặp dòng trống; ngược lại null.</returns>
    public SseEvent? PushLine(string line)
    {
        if (line.Length == 0) return Dispatch();
        if (line[0] == ':') return null;

        int colon = line.IndexOf(':');
        string field = colon < 0 ? line : line[..colon];
        string value = colon < 0 ? string.Empty : line[(colon + 1)..];
        if (value.StartsWith(' ')) value = value[1..];

        switch (field)
        {
            case "event":
                _event = value;
                break;
            case "data":
                if (_hasData) _data.Append('\n');
                _data.Append(value);
                _hasData = true;
                break;
            case "id":
                if (!value.Contains('\0'))
                {
                    _id = value;
                    _hasId = true;
                }
                break;
            case "retry":
                if (value.Length > 0 && value.All(char.IsAsciiDigit) && int.TryParse(value, out int ms)) _retry = ms;
                break;
        }
        return null;
    }

    /// <summary>Hết stream: event dở dang (không có dòng trống kết thúc) bị bỏ theo đặc tả.</summary>
    public void Reset()
    {
        ClearEvent();
        _id = null;
    }

    /// <summary>Xoá phần của event đang ghép; giữ last event ID.</summary>
    private void ClearEvent()
    {
        _data.Clear();
        _hasData = false;
        _event = null;
        _hasId = false;
        _retry = null;
    }

    private SseEvent? Dispatch()
    {
        // Event không có data vẫn báo nếu có retry/id để người dùng thấy, khác trình duyệt (trình duyệt bỏ qua).
        if (!_hasData && _event is null && !_hasId && _retry is null) return null;
        SseEvent e = new(_event, _id, _data.ToString(), _retry);
        ClearEvent();
        return e;
    }
}
