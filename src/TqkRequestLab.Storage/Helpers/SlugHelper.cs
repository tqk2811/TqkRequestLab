using System.Globalization;
using System.Text;

namespace TqkRequestLab.Storage.Helpers;

/// <summary>Đổi tên hiển thị thành slug dùng làm tên file.</summary>
public static class SlugHelper
{
    /// <summary>Chữ thường, bỏ dấu (kể cả đ), ký tự khác chữ/số thành '-'. Rỗng thì trả "untitled".</summary>
    public static string ToSlug(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "untitled";
        string normalized = name.Trim().Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        StringBuilder sb = new(normalized.Length);
        bool lastDash = false;
        foreach (char c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c < 128 && char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
                lastDash = false;
            }
            else if (!lastDash && sb.Length > 0)
            {
                sb.Append('-');
                lastDash = true;
            }
        }
        string slug = sb.ToString().TrimEnd('-');
        return slug.Length == 0 ? "untitled" : slug;
    }
}
