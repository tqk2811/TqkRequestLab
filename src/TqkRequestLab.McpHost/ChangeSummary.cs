using System.Text;
using TqkRequestLab.Core.Helpers;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.McpHost;

/// <summary>Tóm tắt ngắn cho hộp thoại xác nhận thay đổi của AI (đã cắt độ dài, không làm tràn hộp thoại).</summary>
public static class ChangeSummary
{
    public const int MaxDiffLines = 12;
    public const int MaxLineChars = 120;
    public const int MaxFiles = 20;

    /// <summary>Các dòng YAML bị xoá (<c>-</c>) / thêm (<c>+</c>), tối đa <see cref="MaxDiffLines"/> dòng; null nếu không đổi gì.</summary>
    public static string? YamlDiff(string oldYaml, string newYaml)
    {
        string diff = LineDiff.Unified(oldYaml, newYaml, "", "");
        if (diff.Length == 0) return null;
        List<string> changed = diff.Split('\n').Skip(3).Where(l => l.Length > 0 && l[0] is '-' or '+').ToList();
        if (changed.Count == 0) return null;
        StringBuilder sb = new();
        foreach (string line in changed.Take(MaxDiffLines)) sb.Append(Cut(line, MaxLineChars)).Append('\n');
        if (changed.Count > MaxDiffLines) sb.Append($"... (+{changed.Count - MaxDiffLines} more lines)\n");
        return sb.ToString().TrimEnd('\n');
    }

    /// <summary>Danh sách file cách nhau dấu phẩy, tối đa <see cref="MaxFiles"/> tên.</summary>
    public static string FileList(IReadOnlyList<string> files)
        => string.Join(", ", files.Take(MaxFiles)) + (files.Count > MaxFiles ? $", ... (+{files.Count - MaxFiles} more)" : "");

    /// <summary>Định dạng nhận ra và số request sẽ được tạo; nội dung không đọc được thì ném lỗi như khi nhập thật.</summary>
    public static string Import(ImportFormatRegistry formats, string content, string? sourceName)
    {
        ICollectionImporter importer = formats.Detect(content) ?? throw new UnknownImportFormatException();
        ImportedCollection collection = importer.Read(content, sourceName);
        string summary = $"{importer.FormatId}: {collection.Root.EnumerateRequests().Count()} request(s)";
        return string.IsNullOrWhiteSpace(sourceName) ? summary : summary + " (" + sourceName + ")";
    }

    /// <summary>Cắt kèm dấu <c>…</c>, không cắt đôi cặp surrogate.</summary>
    public static string Cut(string text, int max) => text.Length <= max ? text : Take(text, max) + "…";

    /// <summary>Tối đa <paramref name="max"/> ký tự đầu, không cắt đôi cặp surrogate (thiếu một ký tự nếu điểm cắt rơi giữa cặp).</summary>
    public static string Take(string text, int max)
    {
        if (text.Length <= max) return text;
        int end = max > 0 && char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
        return text[..end];
    }

    /// <summary>Làm sạch chuỗi do AI đưa vào trước khi hiện trong hộp thoại: bỏ ký tự điều khiển và ký tự định hướng (bidi override) — xuống dòng/tab thành khoảng trắng, trừ khi giữ xuống dòng.</summary>
    public static string Sanitize(string text, int max, bool keepNewLines)
    {
        StringBuilder sb = new(Math.Min(text.Length, max + 1));
        foreach (char c in text.Replace("\r\n", "\n"))
        {
            if (c == '\n' && keepNewLines) sb.Append(Environment.NewLine);
            else if (c is '\n' or '\r' or '\t') sb.Append(' ');
            else if (char.IsControl(c) || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or '\u2028' or '\u2029') continue;
            else sb.Append(c);
        }
        return Cut(sb.ToString(), max);
    }
}
