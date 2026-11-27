namespace TqkRequestLab.Core.Interfaces;

/// <summary>Thay biến <c>{{name}}</c> trong chuỗi.</summary>
public interface IVariableResolver
{
    /// <summary>Thay mọi biến tìm được; biến không có giá trị giữ nguyên văn bản <c>{{name}}</c>.</summary>
    string Resolve(string? input);

    bool TryGetValue(string name, out string value);
}
