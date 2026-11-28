using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.McpHost.Models;
using TqkRequestLab.Storage;
using TqkRequestLab.Storage.Models;

namespace TqkRequestLab.McpHost;

/// <summary>
/// Sửa workspace theo yêu cầu của AI qua đúng các hàm lưu của <see cref="WorkspaceStore"/>/<see cref="WorkspaceVariablesWriter"/>
/// mà giao diện dùng. Không lo phần giao diện (lưu editor, nạp lại cây): phía gọi làm trước/sau.
/// Không sở hữu <see cref="WorkspaceStore"/>.
/// </summary>
public class WorkspaceMutator
{
    private readonly WorkspaceStore _store;
    private readonly Workspace _workspace;
    private readonly WorkspacePathResolver _paths;

    public WorkspaceMutator(WorkspaceStore store, Workspace workspace)
    {
        _store = store;
        _workspace = workspace;
        _paths = new WorkspacePathResolver(workspace);
    }

    public WorkspacePathResolver Paths => _paths;

    /// <summary>Đứng ở gốc thì request gRPC/MCP vào <c>grpc/</c>/<c>mcp/</c> như khi tạo từ giao diện.</summary>
    /// <returns>File request vừa tạo (đường dẫn đầy đủ).</returns>
    public string CreateRequest(string? folderPath, string yaml, string? name)
    {
        WorkspaceFolder folder = _paths.FindFolder(folderPath);
        RequestItem request = Parse(yaml);
        if (!string.IsNullOrWhiteSpace(name)) request.Name = name.Trim();
        if (string.IsNullOrWhiteSpace(request.Name)) throw new WorkspaceOperationException("Request name is empty.");
        if (folder == _workspace.Requests) folder = _store.GetDefaultFolder(_workspace, request.Kind);
        return _store.CreateRequest(folder, request).FilePath;
    }

    /// <summary>Thay toàn bộ nội dung request bằng <paramref name="yaml"/>; YAML không có <c>order</c> thì giữ thứ tự cũ.</summary>
    /// <returns>File request đã ghi.</returns>
    public string UpdateRequest(string path, string yaml)
    {
        WorkspaceRequest entry = _paths.FindRequest(path);
        RequestItem request = Parse(yaml);
        if (!string.Equals(request.Kind, entry.Request.Kind, StringComparison.OrdinalIgnoreCase))
            throw new WorkspaceOperationException($"Cannot change kind from '{entry.Request.Kind}' to '{request.Kind}'; delete the request and create a new one.");
        if (request.Order == 0) request.Order = entry.Request.Order;
        entry.Request = request;
        _store.SaveRequest(entry);
        return entry.FilePath;
    }

    /// <returns>File request đã xoá.</returns>
    public string DeleteRequest(string path)
    {
        WorkspaceRequest entry = _paths.FindRequest(path);
        _store.DeleteRequest(entry);
        return entry.FilePath;
    }

    /// <returns>Thư mục vừa tạo.</returns>
    public string CreateFolder(string? parentPath, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new WorkspaceOperationException("Folder name is empty.");
        return _store.CreateFolder(_paths.FindFolder(parentPath), name.Trim()).DirectoryPath;
    }

    public void RenameFolder(string path, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) throw new WorkspaceOperationException("Folder name is empty.");
        WorkspaceFolder folder = RequireNonRoot(path);
        folder.Settings.Name = newName.Trim();
        _store.SaveFolderSettings(folder);
    }

    /// <returns>Mọi file request nằm trong folder đã xoá.</returns>
    public IReadOnlyList<string> DeleteFolder(string path)
    {
        WorkspaceFolder folder = RequireNonRoot(path);
        List<string> files = Enumerate(folder).ToList();
        _store.DeleteFolder(folder);
        return files;

        static IEnumerable<string> Enumerate(WorkspaceFolder f)
            => f.Requests.Select(r => r.FilePath).Concat(f.Folders.SelectMany(Enumerate));
    }

    public void UpsertEnvironment(EnvironmentUpdate update)
    {
        if (string.IsNullOrWhiteSpace(update.Name)) throw new WorkspaceOperationException("Environment name is empty.");
        EnvironmentSettings? existing = FindEnvironment(update.Name);
        string newName = (update.RenameTo ?? existing?.Name ?? update.Name).Trim();
        if (newName.Length == 0) throw new WorkspaceOperationException("Environment name is empty.");
        if (FindEnvironment(newName) is { } clash && clash != existing)
            throw new WorkspaceOperationException($"Environment '{newName}' already exists.");

        Dictionary<string, string> variables = new(existing?.Variables ?? new());
        Apply(variables, update.Changes.Variables);
        Dictionary<string, string> secrets = existing is not null && _workspace.Secrets.Environments.TryGetValue(existing.Name, out Dictionary<string, string>? old)
            ? new(old)
            : new();
        Apply(secrets, update.Changes.Secrets);
        new WorkspaceVariablesWriter(_store).Write(_workspace, _workspace.Settings.Variables, _workspace.Secrets.Variables,
            [new EnvironmentEdit { Existing = existing, Name = newName, Variables = variables, Secrets = secrets }], [], []);
    }

    public void DeleteEnvironment(string name)
    {
        EnvironmentSettings env = FindEnvironment(name) ?? throw new WorkspaceOperationException($"Environment '{name}' not found.");
        new WorkspaceVariablesWriter(_store).Write(_workspace, _workspace.Settings.Variables, _workspace.Secrets.Variables, [], [env], []);
    }

    public void UpdateWorkspaceVariables(VariablesUpdate update)
    {
        Dictionary<string, string> variables = new(_workspace.Settings.Variables);
        Apply(variables, update.Variables);
        Dictionary<string, string> secrets = new(_workspace.Secrets.Variables);
        Apply(secrets, update.Secrets);
        new WorkspaceVariablesWriter(_store).Write(_workspace, variables, secrets, [], [], []);
    }

    /// <summary>Nhập nội dung (cURL, OpenAPI, Postman, Insomnia, HAR, .http) qua <see cref="ContentImporter"/> như nút Import của giao diện.</summary>
    /// <remarks>Lỗi giữa chừng có thể đã ghi một phần xuống đĩa: phía gọi nạp lại workspace dù thành công hay lỗi.</remarks>
    public ImportInfo Import(ImportFormatRegistry formats, string? folderPath, string content, string? sourceName)
    {
        if (string.IsNullOrWhiteSpace(content)) throw new WorkspaceOperationException("Import content is empty.");
        WorkspaceFolder target = _paths.FindFolder(folderPath);
        ContentImportResult result;
        try
        {
            result = new ContentImporter(_store, formats).Import(_workspace, target, content, sourceName);
        }
        catch (UnknownImportFormatException)
        {
            throw new WorkspaceOperationException("Unknown import format. Supported: " + string.Join(", ", formats.Importers.Select(i => i.FormatId)) + ".");
        }
        return new ImportInfo
        {
            Format = result.FormatId,
            RequestCount = result.Collection.Root.EnumerateRequests().Count(),
            CreatedPath = result.CreatedPath is null ? null : _paths.ToRelative(result.CreatedPath),
            MovedSecrets = result.MovedSecrets,
            Warnings = result.Collection.Warnings.Distinct().ToList(),
        };
    }

    private RequestItem Parse(string yaml)
    {
        if (string.IsNullOrWhiteSpace(yaml)) throw new WorkspaceOperationException("Request YAML is empty.");
        try
        {
            return _store.ParseRequest(yaml);
        }
        catch (YamlDotNet.Core.YamlException ex)
        {
            throw new WorkspaceOperationException("Invalid request YAML: " + ex.Message);
        }
        catch (NotSupportedException ex)
        {
            throw new WorkspaceOperationException(ex.Message);
        }
    }

    private WorkspaceFolder RequireNonRoot(string path)
    {
        WorkspaceFolder folder = _paths.FindFolder(path);
        if (folder.Parent is null) throw new WorkspaceOperationException("The root folder cannot be renamed or deleted.");
        return folder;
    }

    private EnvironmentSettings? FindEnvironment(string name)
        => _workspace.Environments.FirstOrDefault(e => string.Equals(e.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    private static void Apply(Dictionary<string, string> target, IReadOnlyDictionary<string, string?>? changes)
    {
        if (changes is null) return;
        foreach ((string key, string? value) in changes)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            if (value is null) target.Remove(key);
            else target[key] = value;
        }
    }
}
