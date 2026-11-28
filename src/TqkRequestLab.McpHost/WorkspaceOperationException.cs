namespace TqkRequestLab.McpHost;

/// <summary>Thao tác của AI không làm được (chưa mở workspace, sai đường dẫn, người dùng từ chối...); lời báo trả thẳng cho AI.</summary>
public class WorkspaceOperationException : Exception
{
    public WorkspaceOperationException(string message) : base(message) { }
}
