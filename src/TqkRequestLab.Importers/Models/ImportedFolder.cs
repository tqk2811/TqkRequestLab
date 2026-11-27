using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Importers.Models;

/// <summary>Một folder trong collection trung gian (chưa gắn với đường dẫn trên đĩa).</summary>
public class ImportedFolder
{
    public required string Name { get; set; }

    /// <summary>Header/auth/biến kế thừa của folder. <see cref="FolderSettings.Name"/> và <see cref="FolderSettings.Order"/> bị bỏ qua khi ghi.</summary>
    public FolderSettings Settings { get; set; } = new();

    public List<ImportedFolder> Folders { get; } = new();

    public List<HttpRequestItem> Requests { get; } = new();

    public IEnumerable<HttpRequestItem> EnumerateRequests()
    {
        foreach (HttpRequestItem r in Requests) yield return r;
        foreach (ImportedFolder f in Folders)
            foreach (HttpRequestItem r in f.EnumerateRequests()) yield return r;
    }
}
