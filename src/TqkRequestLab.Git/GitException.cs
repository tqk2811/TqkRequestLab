namespace TqkRequestLab.Git;

/// <summary>Thao tác git không làm được (chưa cấu hình tên/email, không có upstream, xung đột, sai credential...).</summary>
public class GitException : Exception
{
    public GitException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
