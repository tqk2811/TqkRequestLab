namespace TqkRequestLab.Core.Variables;

/// <summary>
/// Chép lại biến runtime sau một lần chạy trên bản sao: chỉ các khoá lần chạy đó đã đặt/đổi/xoá so với lúc bắt đầu,
/// để hai lần gửi chạy chồng nhau (giao diện + MCP) không xoá mất biến của nhau.
/// </summary>
public static class RuntimeVariableMerge
{
    /// <param name="start">Bản sao lúc bắt đầu chạy.</param>
    /// <param name="end">Bản sao sau khi chạy (script đã sửa).</param>
    /// <param name="target">Biến runtime dùng chung, có thể đã bị lần chạy khác đổi trong lúc chờ.</param>
    public static void Apply(IReadOnlyDictionary<string, string> start, IReadOnlyDictionary<string, string> end, IDictionary<string, string> target)
    {
        foreach ((string key, string value) in end)
            if (!start.TryGetValue(key, out string? before) || before != value) target[key] = value;
        foreach (string key in start.Keys)
            if (!end.ContainsKey(key)) target.Remove(key);
    }
}
