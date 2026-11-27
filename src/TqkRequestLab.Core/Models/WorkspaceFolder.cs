namespace TqkRequestLab.Core.Models;

/// <summary>Một thư mục trong cây <c>requests/</c>.</summary>
public class WorkspaceFolder
{
    public required string DirectoryPath { get; set; }

    public FolderSettings Settings { get; set; } = new();

    /// <summary>null với folder gốc <c>requests/</c>.</summary>
    public WorkspaceFolder? Parent { get; set; }

    public List<WorkspaceFolder> Folders { get; } = new();

    public List<WorkspaceRequest> Requests { get; } = new();

    /// <summary>
    /// false với folder chỉ treo vào cây để hiện chung (vd <c>grpc/</c>, <c>mcp/</c> nằm ngoài <c>requests/</c>):
    /// header/auth của các folder phía trên KHÔNG được kế thừa xuống, tránh gửi credential của API chính tới server khác.
    /// </summary>
    public bool InheritsHeadersAndAuth { get; set; } = true;

    public string DisplayName => string.IsNullOrWhiteSpace(Settings.Name)
        ? Path.GetFileName(DirectoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        : Settings.Name;

    /// <summary>Chuỗi folder từ gốc xuống tới folder này.</summary>
    public IReadOnlyList<WorkspaceFolder> GetAncestorsFromRoot()
    {
        List<WorkspaceFolder> chain = new();
        for (WorkspaceFolder? f = this; f is not null; f = f.Parent)
            chain.Add(f);
        chain.Reverse();
        return chain;
    }
}
