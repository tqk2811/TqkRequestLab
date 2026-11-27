using System.Text;

namespace TqkRequestLab.Importers.Curl;

/// <summary>
/// Tách lệnh cURL thành các tham số theo luật quote của bash (<c>'...'</c>, <c>"..."</c>, <c>$'...'</c>, <c>\</c>)
/// và cả kiểu cmd của Windows (<c>^</c> nối dòng, <c>^"</c>) mà trình duyệt sinh khi "Copy as cURL (cmd)".
/// Ranh giới giữa hai lệnh (xuống dòng không nối, <c>;</c>, <c>&amp;&amp;</c>) trả về là <c>null</c>.
/// </summary>
public class CurlTokenizer
{
    private readonly string _text;
    private readonly bool _cmdStyle;
    private int _pos;

    public CurlTokenizer(string text)
    {
        string normalized = text.Replace("\r\n", "\n");
        // Chỉ coi là kiểu cmd khi thấy dấu hiệu rõ: "^" cuối dòng hoặc ^" trong chuỗi.
        _cmdStyle = normalized.Contains("^\n", StringComparison.Ordinal) || normalized.Contains("^\"", StringComparison.Ordinal);
        _text = _cmdStyle ? StripCarets(normalized) : normalized;
    }

    /// <summary>Bước của cmd.exe: <c>^</c> cuối dòng nối dòng, <c>^x</c> thành <c>x</c>. Phần còn lại theo luật tách tham số của Windows.</summary>
    private static string StripCarets(string text)
    {
        StringBuilder sb = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '^' && i + 1 < text.Length)
            {
                i++;
                sb.Append(text[i] == '\n' ? ' ' : text[i]);
                continue;
            }
            sb.Append(text[i]);
        }
        return sb.ToString();
    }

    public List<string?> Tokenize()
    {
        List<string?> tokens = new();
        while (true)
        {
            SkipBlanks();
            if (_pos >= _text.Length) break;
            char c = _text[_pos];
            if (c == '\n' || c == ';')
            {
                _pos++;
                tokens.Add(null);
                continue;
            }
            if (c == '&' && Peek(1) == '&')
            {
                _pos += 2;
                tokens.Add(null);
                continue;
            }
            if (c == '|')
            {
                // Lệnh pipe phía sau không thuộc curl: bỏ tới hết dòng.
                while (_pos < _text.Length && _text[_pos] != '\n') _pos++;
                continue;
            }
            tokens.Add(ReadWord());
        }
        return tokens;
    }

    private char Peek(int offset) => _pos + offset < _text.Length ? _text[_pos + offset] : '\0';

    private void SkipBlanks()
    {
        while (_pos < _text.Length)
        {
            char c = _text[_pos];
            if (c is ' ' or '\t') { _pos++; continue; }
            if (c == '\\' && !_cmdStyle && Peek(1) == '\n') { _pos += 2; continue; }
            break;
        }
    }

    private string ReadWord()
    {
        StringBuilder sb = new();
        while (_pos < _text.Length)
        {
            char c = _text[_pos];
            if (c is ' ' or '\t' or '\n' or ';' or '|') break;
            if (c == '&' && Peek(1) == '&') break;

            if (c == '\\')
            {
                if (_cmdStyle)
                {
                    if (Peek(1) == '"') { sb.Append('"'); _pos += 2; }
                    else { sb.Append(c); _pos++; }
                    continue;
                }
                if (Peek(1) == '\n') { _pos += 2; continue; }
                if (_pos + 1 < _text.Length) sb.Append(_text[_pos + 1]);
                _pos += 2;
                continue;
            }
            if (c == '\'' && !_cmdStyle)
            {
                int end = _text.IndexOf('\'', _pos + 1);
                if (end < 0) end = _text.Length;
                sb.Append(_text, _pos + 1, end - _pos - 1);
                _pos = Math.Min(end + 1, _text.Length);
                continue;
            }
            if (c == '$' && Peek(1) == '\'' && !_cmdStyle)
            {
                _pos += 2;
                ReadAnsiC(sb);
                continue;
            }
            if (c == '"')
            {
                _pos++;
                ReadDoubleQuoted(sb);
                continue;
            }
            sb.Append(c);
            _pos++;
        }
        return sb.ToString();
    }

    private void ReadDoubleQuoted(StringBuilder sb)
    {
        while (_pos < _text.Length)
        {
            char c = _text[_pos];
            if (c == '"') { _pos++; return; }
            if (c == '\\')
            {
                char n = Peek(1);
                bool escapable = _cmdStyle ? n is '"' or '\\' : n is '"' or '\\' or '$' or '`';
                if (escapable)
                {
                    sb.Append(n);
                    _pos += 2;
                    continue;
                }
                if (!_cmdStyle && n == '\n') { _pos += 2; continue; }
            }
            sb.Append(c);
            _pos++;
        }
    }

    private void ReadAnsiC(StringBuilder sb)
    {
        while (_pos < _text.Length)
        {
            char c = _text[_pos];
            if (c == '\'') { _pos++; return; }
            if (c == '\\' && _pos + 1 < _text.Length)
            {
                char n = _text[_pos + 1];
                _pos += 2;
                switch (n)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u' when TryHex(4, out char u): sb.Append(u); break;
                    case 'x' when TryHex(2, out char x): sb.Append(x); break;
                    default: sb.Append(n); break;
                }
                continue;
            }
            sb.Append(c);
            _pos++;
        }
    }

    private bool TryHex(int length, out char value)
    {
        value = '\0';
        if (_pos + length > _text.Length
            || !int.TryParse(_text.AsSpan(_pos, length), System.Globalization.NumberStyles.HexNumber, null, out int code))
            return false;
        value = (char)code;
        _pos += length;
        return true;
    }
}
