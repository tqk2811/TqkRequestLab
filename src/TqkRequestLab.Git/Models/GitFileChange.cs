using TqkRequestLab.Git.Enums;

namespace TqkRequestLab.Git.Models;

/// <summary>Một file có thay đổi so với HEAD (đã stage hay chưa đều tính).</summary>
/// <param name="Path">Đường dẫn tương đối gốc repo, phân cách <c>/</c>.</param>
public record GitFileChange(string Path, GitChangeKind Kind);
