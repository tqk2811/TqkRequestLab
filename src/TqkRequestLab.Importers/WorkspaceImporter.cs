using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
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
        // Tách secret ở một chỗ chung cho mọi định dạng (Insomnia, .http, OpenAPI... không tự gọi); gọi lại trên collection đã tách là vô hại.
        new SecretExtractor(collection, WorkspacePublicNames(workspace)).Apply();
        SaveSecrets(workspace, collection);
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

    /// <summary>
    /// Ghi <see cref="ImportedCollection.Secrets"/> và <see cref="ImportedCollection.EnvironmentSecrets"/> vào <c>.secrets.local.yaml</c>.
    /// Phải gọi TRƯỚC khi ghi request: tên biến đã có trong workspace với giá trị khác thì đổi sang tên mới
    /// và sửa luôn tham chiếu <c>{{tên}}</c> trong collection. Secret của environment trùng tên thì giữ giá trị đang có.
    /// </summary>
    public void SaveSecrets(Workspace workspace, ImportedCollection collection)
    {
        if (collection.Secrets.Count == 0 && collection.EnvironmentSecrets.Count == 0) return;
        Dictionary<string, string> target = workspace.Secrets.Variables;
        // Secret xếp cuối khi thay biến: tên trùng biến công khai (workspace, environment, collection) sẽ bị che, phải đổi tên.
        HashSet<string> reserved = WorkspacePublicNames(workspace);
        reserved.UnionWith(SecretExtractor.CollectPublicNames(collection));
        foreach ((string name, string value) in collection.Secrets.ToList())
        {
            if (reserved.Contains(name) || (target.TryGetValue(name, out string? current) && current != value))
            {
                string renamed = target.FirstOrDefault(kv => kv.Value == value && !reserved.Contains(kv.Key)).Key
                    ?? UniqueName(target, collection.Secrets, reserved, name);
                RenameVariable(collection.Root, name, renamed);
                collection.Secrets.Remove(name);
                collection.Secrets[renamed] = value;
                target[renamed] = value;
            }
            else
            {
                target[name] = value;
            }
        }
        foreach ((string imported, Dictionary<string, string> vars) in collection.EnvironmentSecrets)
        {
            // MergeEnvironment khớp environment không phân biệt hoa thường; secret phải theo đúng tên environment đang có
            // vì lúc thay biến tra secret theo tên environment.
            string env = workspace.Environments.FirstOrDefault(e => string.Equals(e.Name, imported, StringComparison.OrdinalIgnoreCase))?.Name
                ?? workspace.Secrets.Environments.Keys.FirstOrDefault(k => string.Equals(k, imported, StringComparison.OrdinalIgnoreCase))
                ?? imported;
            if (!workspace.Secrets.Environments.TryGetValue(env, out Dictionary<string, string>? existing))
                workspace.Secrets.Environments[env] = existing = new();
            foreach ((string key, string value) in vars) existing.TryAdd(key, value);
        }
        _store.SaveSecrets(workspace.Secrets);
    }

    private static string UniqueName(Dictionary<string, string> a, Dictionary<string, string> b, HashSet<string> reserved, string baseName)
    {
        string name = baseName;
        for (int i = 2; a.ContainsKey(name) || b.ContainsKey(name) || reserved.Contains(name); i++) name = baseName + i;
        return name;
    }

    /// <summary>Tên biến công khai đã có trong workspace: biến workspace và biến của mọi environment.</summary>
    private static HashSet<string> WorkspacePublicNames(Workspace workspace)
    {
        HashSet<string> names = new(workspace.Settings.Variables.Keys);
        foreach (EnvironmentSettings env in workspace.Environments) names.UnionWith(env.Variables.Keys);
        return names;
    }

    /// <summary>
    /// Đổi <c>{{old}}</c> thành <c>{{new}}</c> trong auth, header, url, body và giá trị biến folder/request
    /// (biến secret của collection có thể nằm ở bất kỳ đâu, kể cả trong biến khác như <c>auth: Bearer {{token}}</c>).
    /// </summary>
    private static void RenameVariable(ImportedFolder folder, string oldName, string newName)
    {
        string from = "{{" + oldName + "}}", to = "{{" + newName + "}}";
        string? Swap(string? s) => s?.Replace(from, to, StringComparison.Ordinal);
        void SwapAll(Dictionary<string, string> values)
        {
            foreach (string key in values.Keys.ToList()) values[key] = Swap(values[key])!;
        }
        void Fix(AuthSettings a, Dictionary<string, string> headers, Dictionary<string, string> variables)
        {
            a.Username = Swap(a.Username);
            a.Password = Swap(a.Password);
            a.Token = Swap(a.Token);
            a.Key = Swap(a.Key);
            a.Value = Swap(a.Value);
            a.TokenUrl = Swap(a.TokenUrl);
            a.AuthorizationUrl = Swap(a.AuthorizationUrl);
            a.ClientId = Swap(a.ClientId);
            a.ClientSecret = Swap(a.ClientSecret);
            a.Scope = Swap(a.Scope);
            a.RedirectUri = Swap(a.RedirectUri);
            SwapAll(headers);
            SwapAll(variables);
        }
        Fix(folder.Settings.Auth, folder.Settings.Headers, folder.Settings.Variables);
        foreach (HttpRequestItem r in folder.Requests)
        {
            Fix(r.Auth, r.Headers, r.Variables);
            r.Url = Swap(r.Url)!;
            r.Body.Content = Swap(r.Body.Content);
        }
        foreach (ImportedFolder sub in folder.Folders) RenameVariable(sub, oldName, newName);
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

    /// <summary>Dựng collection từ một folder của workspace để xuất (request HTTP, GraphQL và SSE dưới dạng HTTP).</summary>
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
        {
            // GraphQL/SSE xuất thành request HTTP tương đương; WebSocket/gRPC/MCP chưa có chỗ chứa ở các định dạng ngoài.
            HttpRequestItem? http = r.Request switch
            {
                HttpRequestItem h => (HttpRequestItem)h.Clone(),
                GraphQlRequestItem g => g.ToHttpRequest(),
                SseRequestItem s => s.ToHttpRequest(),
                _ => null,
            };
            if (http is not null) result.Requests.Add(http);
        }
        foreach (WorkspaceFolder sub in folder.Folders)
            result.Folders.Add(ToImported(sub));
        return result;
    }
}
