using System.Text;

namespace TqkRequestLab.Core.Helpers;

/// <summary>So khác biệt theo dòng (LCS), xuất dạng unified diff của cả file (mọi dòng, không cắt ngữ cảnh).</summary>
public static class LineDiff
{
    /// <summary>Quá ngưỡng này (số dòng cũ × mới) thì không chạy LCS, coi như xoá hết rồi thêm hết.</summary>
    private const long MaxCells = 4_000_000;

    /// <returns>Chuỗi rỗng nếu hai bản giống nhau (bỏ qua khác biệt CRLF/LF).</returns>
    public static string Unified(string oldText, string newText, string oldLabel, string newLabel)
    {
        string[] a = Split(oldText), b = Split(newText);
        if (a.SequenceEqual(b, StringComparer.Ordinal)) return string.Empty;
        StringBuilder sb = new();
        sb.Append("--- ").Append(oldLabel).Append('\n');
        sb.Append("+++ ").Append(newLabel).Append('\n');
        sb.Append("@@ -1,").Append(a.Length).Append(" +1,").Append(b.Length).Append(" @@\n");
        foreach ((char mark, string line) in Lines(a, b)) sb.Append(mark).Append(line).Append('\n');
        return sb.ToString();
    }

    private static string[] Split(string text)
    {
        string normalized = text.Replace("\r\n", "\n");
        if (normalized.EndsWith('\n')) normalized = normalized[..^1];
        return normalized.Length == 0 ? [] : normalized.Split('\n');
    }

    private static IEnumerable<(char Mark, string Line)> Lines(string[] a, string[] b)
    {
        if ((long)a.Length * b.Length > MaxCells)
        {
            foreach (string x in a) yield return ('-', x);
            foreach (string y in b) yield return ('+', y);
            yield break;
        }
        // lcs[i, j] = độ dài LCS của a[i..] và b[j..].
        int[,] lcs = new int[a.Length + 1, b.Length + 1];
        for (int i = a.Length - 1; i >= 0; i--)
            for (int j = b.Length - 1; j >= 0; j--)
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        int p = 0, q = 0;
        while (p < a.Length && q < b.Length)
        {
            if (a[p] == b[q]) { yield return (' ', a[p]); p++; q++; }
            else if (lcs[p + 1, q] >= lcs[p, q + 1]) yield return ('-', a[p++]);
            else yield return ('+', b[q++]);
        }
        while (p < a.Length) yield return ('-', a[p++]);
        while (q < b.Length) yield return ('+', b[q++]);
    }
}
