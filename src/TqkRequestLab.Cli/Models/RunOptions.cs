using TqkRequestLab.Cli.Enums;

namespace TqkRequestLab.Cli.Models;

/// <summary>Tham số của lệnh <c>trl run</c>.</summary>
internal class RunOptions
{
    public required string Workspace { get; init; }

    /// <summary>Folder trong <c>requests/</c>, phân cách bằng <c>/</c>; khớp tên thư mục hoặc tên hiển thị.</summary>
    public string? Folder { get; init; }

    public string? Environment { get; init; }

    public ReporterType? Reporter { get; init; }

    /// <summary>File ghi báo cáo; null thì in ra stdout.</summary>
    public string? Output { get; init; }

    public bool Bail { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Cho phép mở trình duyệt đăng nhập OAuth2 (authorization code); mặc định tắt cho CI.</summary>
    public bool Interactive { get; init; }
}
