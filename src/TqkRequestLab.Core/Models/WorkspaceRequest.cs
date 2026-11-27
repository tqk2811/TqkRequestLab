namespace TqkRequestLab.Core.Models;

/// <summary>Request đã nạp từ đĩa, kèm đường dẫn file và folder chứa nó.</summary>
public class WorkspaceRequest
{
    public required string FilePath { get; set; }

    public required RequestItem Request { get; set; }

    public required WorkspaceFolder Parent { get; set; }
}
