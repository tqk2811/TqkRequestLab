using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Curl;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Importers;

/// <summary>
/// Nhập một đoạn nội dung (tự nhận định dạng) vào folder đích của workspace: cURL đi thẳng vào folder đích,
/// định dạng collection thì tạo folder mới theo tên collection. Dùng chung cho giao diện và MCP.
/// Không sở hữu <see cref="WorkspaceStore"/> hay <see cref="ImportFormatRegistry"/>.
/// </summary>
public class ContentImporter
{
    private readonly WorkspaceStore _store;
    private readonly ImportFormatRegistry _formats;

    public ContentImporter(WorkspaceStore store, ImportFormatRegistry formats)
    {
        _store = store;
        _formats = formats;
    }

    /// <exception cref="UnknownImportFormatException">Không nhận ra định dạng.</exception>
    /// <exception cref="ImportException">Nội dung không hợp lệ.</exception>
    /// <remarks>Thư viện phân tích có thể ném đủ loại lỗi khác; lỗi giữa chừng có thể đã ghi một phần xuống đĩa.</remarks>
    public ContentImportResult Import(Workspace workspace, WorkspaceFolder target, string content, string? sourceName)
    {
        // Detect cũng chạy code phân tích của từng importer nên có thể ném lỗi.
        ICollectionImporter importer = _formats.Detect(content) ?? throw new UnknownImportFormatException();
        ImportedCollection collection = importer.Read(content, sourceName);
        string? created = null;
        if (importer is CurlImporter)
        {
            new WorkspaceImporter(_store).SaveSecrets(workspace, collection);
            foreach (HttpRequestItem request in collection.Root.Requests)
                created = _store.CreateRequest(target, request).FilePath;
        }
        else
        {
            created = new WorkspaceImporter(_store).Import(workspace, target, collection).DirectoryPath;
        }
        List<string> movedSecrets = collection.Secrets.Keys
            .Concat(collection.EnvironmentSecrets.SelectMany(e => e.Value.Keys.Select(k => $"{e.Key}: {k}")))
            .ToList();
        return new ContentImportResult
        {
            FormatId = importer.FormatId,
            Collection = collection,
            CreatedPath = created,
            MovedSecrets = movedSecrets,
        };
    }
}
