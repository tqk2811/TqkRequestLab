using System.Text;

namespace TqkRequestLab.Protocols.Http.Sse;

/// <summary>
/// Đọc từng dòng (kết thúc bằng <c>\n</c>, <c>\r\n</c> hoặc <c>\r</c>) nhưng giữ tối đa <see cref="MaxLineChars"/> ký tự mỗi dòng,
/// phần thừa bị bỏ, để server gửi một dòng không bao giờ kết thúc không làm phình bộ nhớ.
/// Không sở hữu <see cref="TextReader"/> nhận vào.
/// </summary>
internal sealed class BoundedLineReader
{
    private readonly TextReader _reader;
    private readonly char[] _buffer = new char[8192];
    private int _pos;
    private int _len;
    private bool _skipLf;

    public BoundedLineReader(TextReader reader, int maxLineChars)
    {
        _reader = reader;
        MaxLineChars = maxLineChars;
    }

    public int MaxLineChars { get; }

    /// <summary>Số ký tự bị bỏ ở dòng vừa đọc (0 nếu dòng không bị cắt).</summary>
    public long LastDropped { get; private set; }

    /// <returns>null khi hết stream.</returns>
    public async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        StringBuilder sb = new();
        LastDropped = 0;
        bool any = false;
        while (true)
        {
            if (_pos == _len)
            {
                _len = await _reader.ReadAsync(_buffer.AsMemory(), cancellationToken);
                _pos = 0;
                if (_len == 0) return any ? sb.ToString() : null;
            }
            char c = _buffer[_pos++];
            if (_skipLf)
            {
                _skipLf = false;
                if (c == '\n') continue;
            }
            any = true;
            if (c == '\n') return sb.ToString();
            if (c == '\r')
            {
                _skipLf = true;
                return sb.ToString();
            }
            if (sb.Length < MaxLineChars) sb.Append(c);
            else LastDropped++;
        }
    }
}
