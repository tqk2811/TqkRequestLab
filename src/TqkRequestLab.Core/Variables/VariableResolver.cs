using System.Text.RegularExpressions;
using TqkRequestLab.Core.Interfaces;

namespace TqkRequestLab.Core.Variables;

/// <summary>
/// Thay biến <c>{{name}}</c> theo danh sách scope xếp từ ưu tiên CAO xuống THẤP; scope đầu tiên có tên biến thì thắng.
/// Giá trị biến được thay tiếp (biến lồng nhau) tối đa <see cref="MaxDepth"/> tầng; vòng lặp thì dừng và giữ nguyên chữ.
/// Tên biến phân biệt hoa thường, khoảng trắng quanh tên bị bỏ (<c>{{ name }}</c>).
/// </summary>
public partial class VariableResolver : IVariableResolver
{
    public const int MaxDepth = 10;

    private readonly IReadOnlyList<IReadOnlyDictionary<string, string>> _scopes;

    public VariableResolver(IEnumerable<IReadOnlyDictionary<string, string>> scopesHighestFirst)
    {
        _scopes = scopesHighestFirst.ToList();
    }

    /// <summary>Bộ thay biến mới có thêm <paramref name="scope"/> ở ưu tiên cao nhất (dictionary được đọc trực tiếp, sửa sau vẫn thấy).</summary>
    public VariableResolver WithTopScope(IReadOnlyDictionary<string, string> scope) => new([scope, .. _scopes]);

    [GeneratedRegex(@"\{\{\s*([^{}\s]+)\s*\}\}")]
    private static partial Regex VariablePattern();

    public bool TryGetValue(string name, out string value)
    {
        foreach (IReadOnlyDictionary<string, string> scope in _scopes)
        {
            if (scope.TryGetValue(name, out string? v))
            {
                value = v;
                return true;
            }
        }
        value = string.Empty;
        return false;
    }

    public string Resolve(string? input)
    {
        if (string.IsNullOrEmpty(input)) return input ?? string.Empty;
        return Resolve(input, new Stack<string>());
    }

    private string Resolve(string input, Stack<string> resolving)
    {
        if (!input.Contains("{{", StringComparison.Ordinal)) return input;
        return VariablePattern().Replace(input, match =>
        {
            string name = match.Groups[1].Value;
            if (resolving.Count >= MaxDepth || resolving.Contains(name) || !TryGetValue(name, out string value))
                return match.Value;
            resolving.Push(name);
            string resolved = Resolve(value, resolving);
            resolving.Pop();
            return resolved;
        });
    }

    /// <summary>Tên các biến xuất hiện trong chuỗi mà không scope nào có.</summary>
    public IReadOnlyList<string> FindUnresolved(string? input)
    {
        if (string.IsNullOrEmpty(input)) return [];
        return VariablePattern().Matches(Resolve(input))
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
