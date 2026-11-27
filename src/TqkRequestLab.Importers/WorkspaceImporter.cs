using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Importers;

/// <summary>
/// Chuyển qua lại giữa <see cref="ImportedCollection"/> và workspace trên đĩa (qua <see cref="WorkspaceStore"/>).
/// Không sở hữu store nhận vào.
/// </summary>
public class WorkspaceImporter
{
    private readonly WorkspaceStore _store;

    public WorkspaceImporter(WorkspaceStore store)
    {
        _store = store;
    }

    /// <summary>
    /// Ghi collection vào một folder mới (tên = tên collection) dưới <paramref name="target"/>.
    /// Environment trùng tên thì chỉ thêm biến còn thiếu, không đè giá trị đang có.
    /// </summary>
    /// <returns>Folder vừa tạo.</returns>
    public WorkspaceFolder Import(Workspace workspace, WorkspaceFolder target, ImportedCollection collection)
    {
        WorkspaceFolder folder = WriteFolder(target, collection.Root);
        foreach (EnvironmentSettings env in collection.Environments)
            MergeEnvironment(workspace, env);
        return folder;
    }

    private WorkspaceFolder WriteFolder(WorkspaceFolder parent, ImportedFolder source)
    {
        WorkspaceFolder folder = _store.CreateFolder(parent, string.IsNullOrWhiteSpace(source.Name) ? "Imported" : source.Name);
        folder.Settings.Headers = new(source.Settings.Headers);
        folder.Settings.Auth = source.Settings.Auth.Clone();
        folder.Settings.Variables = new(source.Settings.Variables);
        _store.SaveFolderSettings(folder);

        foreach (HttpRequestItem request in source.Requests)
            _store.CreateRequest(folder, request.Clone());
        foreach (ImportedFolder sub in source.Folders)
            WriteFolder(folder, sub);
        return folder;
    }

    private void MergeEnvironment(Workspace workspace, EnvironmentSettings imported)
    {
        EnvironmentSettings? existing = workspace.Environments
            .FirstOrDefault(e => string.Equals(e.Name, imported.Name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            existing = new EnvironmentSettings { Name = imported.Name, Variables = new(imported.Variables) };
            workspace.Environments.Add(existing);
        }
        else
        {
            foreach ((string key, string value) in imported.Variables)
                existing.Variables.TryAdd(key, value);
        }
        _store.SaveEnvironment(existing);
    }

    /// <summary>Dựng collection từ một folder của workspace để xuất (chỉ request HTTP).</summary>
    public static ImportedCollection Export(WorkspaceFolder folder, IEnumerable<EnvironmentSettings> environments, string? name = null)
    {
        ImportedCollection collection = new() { Root = ToImported(folder) };
        if (!string.IsNullOrWhiteSpace(name)) collection.Name = name;
        foreach (EnvironmentSettings env in environments)
            collection.Environments.Add(new EnvironmentSettings { Name = env.Name, Variables = new(env.Variables) });
        return collection;
    }

    private static ImportedFolder ToImported(WorkspaceFolder folder)
    {
        ImportedFolder result = new()
        {
            Name = folder.DisplayName,
            Settings = new FolderSettings
            {
                Headers = new(folder.Settings.Headers),
                Auth = folder.Settings.Auth.Clone(),
                Variables = new(folder.Settings.Variables),
            },
        };
        foreach (WorkspaceRequest r in folder.Requests)
            if (r.Request is HttpRequestItem http)
                result.Requests.Add((HttpRequestItem)http.Clone());
        foreach (WorkspaceFolder sub in folder.Folders)
            result.Folders.Add(ToImported(sub));
        return result;
    }
}
