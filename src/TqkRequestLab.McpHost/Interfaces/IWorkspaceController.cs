using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Runner.Models;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost.Interfaces;

/// <summary>
/// Mọi thao tác tool MCP cần trên workspace đang mở. App cài đặt bằng đúng đường đi của giao diện
/// (đưa về UI thread, lưu/nạp lại cây, xử lý xung đột như thao tác của người dùng).
/// Đường dẫn là tương đối gốc workspace, phân cách <c>/</c>; folder gốc là <c>requests</c> (hoặc chuỗi rỗng).
/// Lỗi báo cho AI bằng <see cref="WorkspaceOperationException"/>.
/// </summary>
public interface IWorkspaceController
{
    Task<WorkspaceInfo> GetWorkspaceInfoAsync(CancellationToken cancellationToken);

    /// <param name="maxDepth">Số tầng folder con được liệt kê; null = không giới hạn.</param>
    Task<TreeNodeInfo> GetTreeAsync(string? folderPath, int? maxDepth, CancellationToken cancellationToken);

    Task<RequestDefinition> GetRequestAsync(string path, CancellationToken cancellationToken);

    Task<EnvironmentListInfo> GetEnvironmentsAsync(CancellationToken cancellationToken);

    /// <returns>null nếu request chưa được gửi trong phiên này.</returns>
    Task<RequestRunResult?> GetLastResultAsync(string path, CancellationToken cancellationToken);

    /// <param name="environment">null = environment đang chọn trên giao diện; chuỗi rỗng = không dùng environment.</param>
    Task<RequestRunResult> SendRequestAsync(string path, string? environment, CancellationToken cancellationToken);

    /// <inheritdoc cref="SendRequestAsync" path="/param[@name='environment']"/>
    Task<CollectionRunSummary> RunFolderAsync(string? folderPath, string? environment, bool stopOnFailure, CancellationToken cancellationToken);

    /// <param name="yaml">Nội dung theo định dạng file request.</param>
    /// <param name="name">Đè tên trong YAML; null = giữ.</param>
    /// <returns>Đường dẫn file request vừa tạo.</returns>
    Task<string> CreateRequestAsync(string? folderPath, string yaml, string? name, CancellationToken cancellationToken);

    Task UpdateRequestAsync(string path, string yaml, CancellationToken cancellationToken);

    Task DeleteRequestAsync(string path, CancellationToken cancellationToken);

    /// <returns>Đường dẫn folder vừa tạo.</returns>
    Task<string> CreateFolderAsync(string? parentPath, string name, CancellationToken cancellationToken);

    /// <summary>Đổi tên hiển thị của folder (thư mục trên đĩa giữ nguyên).</summary>
    Task RenameFolderAsync(string path, string newName, CancellationToken cancellationToken);

    Task DeleteFolderAsync(string path, CancellationToken cancellationToken);

    Task UpsertEnvironmentAsync(EnvironmentUpdate update, CancellationToken cancellationToken);

    Task DeleteEnvironmentAsync(string name, CancellationToken cancellationToken);

    Task UpdateWorkspaceVariablesAsync(VariablesUpdate update, CancellationToken cancellationToken);

    Task<ImportInfo> ImportAsync(string? folderPath, string content, string? sourceName, CancellationToken cancellationToken);

    Task<GitStatusInfo> GetGitStatusAsync(CancellationToken cancellationToken);

    /// <param name="path">Đường dẫn tương đối gốc repo, phải nằm trong thư mục workspace; null = diff của mọi file thay đổi trong workspace.</param>
    Task<string> GetGitDiffAsync(string? path, CancellationToken cancellationToken);

    /// <summary>Đúng danh sách file sẽ commit, để hỏi người dùng trước khi commit.</summary>
    /// <param name="paths">File cần commit (tương đối gốc repo, trong workspace); null/rỗng = mọi file thay đổi trong workspace.</param>
    Task<IReadOnlyList<string>> GetGitCommitFilesAsync(IReadOnlyList<string>? paths, CancellationToken cancellationToken);

    /// <param name="files">Danh sách từ <see cref="GetGitCommitFilesAsync"/> mà người dùng đã duyệt.</param>
    /// <returns>SHA của commit.</returns>
    Task<string> GitCommitAsync(string message, IReadOnlyList<string> files, CancellationToken cancellationToken);
}
