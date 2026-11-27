using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage.Models;

namespace TqkRequestLab.Storage;

/// <summary>
/// Ghi một lượt sửa biến (workspace, environment, folder, secret) xuống đĩa theo thứ tự an toàn:
/// <list type="number">
/// <item>Dựng bản secret mới trên bản sao: gỡ mọi secret theo tên CŨ của environment bị đổi tên/xoá trước, rồi mới gán theo tên mới
/// (đổi tên dây chuyền B→C, A→B không làm mất secret).</item>
/// <item>Ghi <c>.secrets.local.yaml</c> trước khi đụng file environment.</item>
/// <item>Xoá file của environment bị xoá và file cũ của environment đổi slug, rồi mới ghi các file theo tên mới
/// (A→B lấy được đúng <c>b.yaml</c> mà B vừa nhả ra).</item>
/// </list>
/// Không sửa object của <see cref="Workspace"/> ngoài <see cref="EnvironmentSettings.FilePath"/>/<see cref="EnvironmentSettings.Name"/>
/// của environment được ghi; phía gọi nạp lại workspace sau đó.
/// </summary>
public class WorkspaceVariablesWriter
{
    private readonly WorkspaceStore _store;

    public WorkspaceVariablesWriter(WorkspaceStore store)
    {
        _store = store;
    }

    public void Write(Workspace workspace, Dictionary<string, string> workspaceVariables, Dictionary<string, string> workspaceSecrets,
        IReadOnlyList<EnvironmentEdit> environments, IReadOnlyList<EnvironmentSettings> deleted,
        IReadOnlyList<(WorkspaceFolder Folder, Dictionary<string, string> Variables)> folders)
    {
        SecretSettings old = workspace.Secrets;
        SecretSettings secrets = new()
        {
            Variables = new(workspaceSecrets),
            Environments = old.Environments.ToDictionary(x => x.Key, x => new Dictionary<string, string>(x.Value)),
        };
        foreach (EnvironmentSettings env in deleted) secrets.Environments.Remove(env.Name);
        foreach (EnvironmentEdit edit in environments)
            if (edit.Existing is not null) secrets.Environments.Remove(edit.Existing.Name);
        foreach (EnvironmentEdit edit in environments)
            if (edit.Secrets.Count > 0) secrets.Environments[edit.Name] = new(edit.Secrets);

        bool hadSecrets = old.Variables.Count > 0 || old.Environments.Count > 0;
        if (hadSecrets || secrets.Variables.Count > 0 || secrets.Environments.Count > 0)
            _store.SaveSecrets(secrets);

        foreach (EnvironmentSettings env in deleted) _store.DeleteEnvironment(env);
        List<(EnvironmentEdit Edit, EnvironmentSettings Env)> toWrite = new();
        foreach (EnvironmentEdit edit in environments)
        {
            EnvironmentSettings env = edit.Existing ?? new EnvironmentSettings { Name = edit.Name };
            if (edit.Existing is not null && env.FilePath is not null && !_store.KeepsFileName(env, edit.Name))
                _store.DeleteEnvironment(env); // FilePath = null: lát nữa ghi theo slug mới
            toWrite.Add((edit, env));
        }
        foreach ((EnvironmentEdit edit, EnvironmentSettings env) in toWrite)
        {
            env.Name = edit.Name;
            env.Variables = new(edit.Variables);
            _store.SaveEnvironment(env);
        }

        if (!SameContent(workspace.Settings.Variables, workspaceVariables))
        {
            workspace.Settings.Variables = new(workspaceVariables);
            _store.SaveSettings(workspace.Settings);
        }
        foreach ((WorkspaceFolder folder, Dictionary<string, string> variables) in folders)
        {
            // Chỉ ghi folder có đổi, để không đẻ _folder.yaml cho mọi thư mục.
            if (SameContent(folder.Settings.Variables, variables)) continue;
            folder.Settings.Variables = new(variables);
            _store.SaveFolderSettings(folder);
        }
        workspace.Secrets = secrets;
    }

    private static bool SameContent(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b)
        => a.Count == b.Count && a.SequenceEqual(b);
}
