using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage;
using TqkRequestLab.Wpf.Enums;
using TqkRequestLab.Wpf.Interfaces;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Cửa sổ sửa biến: biến workspace, các environment (thêm/xoá/đổi tên) và biến folder.
/// Biến đánh dấu secret được ghi vào <c>.secrets.local.yaml</c> (mục chung cho workspace, mục theo tên cho environment),
/// không vào file YAML được git theo dõi. Sửa trên chính các object của <see cref="Workspace"/> lúc lưu; phía gọi nạp lại workspace sau đó.
/// Đổi tên environment thì đổi luôn tên file theo slug mới (<see cref="WorkspaceStore.RenameEnvironment"/>).
/// </summary>
public partial class EnvironmentEditorViewModel : ObservableObject, IDisposable
{
    private static readonly LocalizationManager _loc = LocalizationManager.Instance;

    private readonly WorkspaceStore _store;
    private readonly Workspace _workspace;
    private readonly IDialogService _dialogs;
    private readonly List<VariableScopeViewModel> _deleted = new();

    public EnvironmentEditorViewModel(WorkspaceStore store, Workspace workspace, IDialogService dialogs)
    {
        _store = store;
        _workspace = workspace;
        _dialogs = dialogs;

        VariableScopeViewModel ws = VariableScopeViewModel.ForWorkspace();
        Fill(ws, workspace.Settings.Variables, workspace.Secrets.Variables);
        Add(ws);
        foreach (EnvironmentSettings env in workspace.Environments)
        {
            VariableScopeViewModel scope = VariableScopeViewModel.ForEnvironment(env, env.Name);
            Fill(scope, env.Variables, workspace.Secrets.Environments.GetValueOrDefault(env.Name));
            Add(scope);
        }
        AddFolders(workspace.Requests);
        SelectedScope = Scopes[0];
        IsDirty = false;
        _loc.CultureChanged += OnCultureChanged;
    }

    public ObservableCollection<VariableScopeViewModel> Scopes { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameEnvironmentCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteEnvironmentCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddVariableCommand))]
    private VariableScopeViewModel? _selectedScope;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveVariableCommand))]
    private VariableRowViewModel? _selectedRow;

    [ObservableProperty] private bool _showSecrets;
    [ObservableProperty] private bool _isDirty;

    /// <summary>Đã ghi xuống đĩa ít nhất một lần (phía gọi cần nạp lại workspace).</summary>
    public bool HasSaved { get; private set; }

    partial void OnShowSecretsChanged(bool value)
    {
        foreach (VariableScopeViewModel scope in Scopes)
            foreach (VariableRowViewModel row in scope.Rows) row.RevealSecrets = value;
    }

    private void OnCultureChanged()
    {
        foreach (VariableScopeViewModel scope in Scopes) scope.RefreshTexts();
    }

    private void AddFolders(WorkspaceFolder folder)
    {
        string rel = Path.GetRelativePath(_workspace.RootPath, folder.DirectoryPath).Replace('\\', '/');
        VariableScopeViewModel scope = VariableScopeViewModel.ForFolder(folder, rel);
        Fill(scope, folder.Settings.Variables, null);
        Add(scope);
        foreach (WorkspaceFolder sub in folder.Folders) AddFolders(sub);
    }

    private void Fill(VariableScopeViewModel scope, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string>? secrets)
    {
        foreach ((string name, string value) in values) AddRow(scope, name, value, false);
        if (secrets is null) return;
        foreach ((string name, string value) in secrets) AddRow(scope, name, value, true);
    }

    private VariableRowViewModel AddRow(VariableScopeViewModel scope, string name, string value, bool secret)
    {
        VariableRowViewModel row = new(scope.CanHaveSecrets) { Name = name, Value = value, IsSecret = secret && scope.CanHaveSecrets, RevealSecrets = ShowSecrets };
        row.PropertyChanged += OnRowChanged;
        scope.Rows.Add(row);
        return row;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(VariableRowViewModel.Name) or nameof(VariableRowViewModel.Value) or nameof(VariableRowViewModel.IsSecret))
            IsDirty = true;
    }

    private void Add(VariableScopeViewModel scope)
    {
        scope.Rows.CollectionChanged += OnRowsChanged;
        scope.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(VariableScopeViewModel.Name)) IsDirty = true; };
        Scopes.Add(scope);
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e) => IsDirty = true;

    private int EnvironmentInsertIndex => Scopes.Count(s => s.Kind != VariableScopeKind.Folder);

    [RelayCommand]
    private void AddEnvironment()
    {
        string? name = _dialogs.Prompt(_loc["Env.AddEnvironment"], _loc["Env.EnvironmentName"], "staging")?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (EnvironmentNameTaken(name, null))
        {
            _dialogs.ShowError(_loc.Format("Env.ErrorDuplicateEnvironment", name));
            return;
        }
        VariableScopeViewModel scope = VariableScopeViewModel.ForEnvironment(null, name);
        scope.Rows.CollectionChanged += OnRowsChanged;
        scope.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(VariableScopeViewModel.Name)) IsDirty = true; };
        Scopes.Insert(EnvironmentInsertIndex, scope);
        SelectedScope = scope;
        IsDirty = true;
    }

    private bool CanEditEnvironment() => SelectedScope?.IsEnvironment == true;

    [RelayCommand(CanExecute = nameof(CanEditEnvironment))]
    private void RenameEnvironment()
    {
        if (SelectedScope is not { IsEnvironment: true } scope) return;
        string? name = _dialogs.Prompt(_loc["Env.RenameEnvironment"], _loc["Env.EnvironmentName"], scope.Name)?.Trim();
        if (string.IsNullOrEmpty(name) || name == scope.Name) return;
        if (EnvironmentNameTaken(name, scope))
        {
            _dialogs.ShowError(_loc.Format("Env.ErrorDuplicateEnvironment", name));
            return;
        }
        scope.Name = name;
    }

    [RelayCommand(CanExecute = nameof(CanEditEnvironment))]
    private void DeleteEnvironment()
    {
        if (SelectedScope is not { IsEnvironment: true } scope) return;
        if (!_dialogs.Confirm(_loc.Format("Env.ConfirmDelete", scope.Name))) return;
        int index = Scopes.IndexOf(scope);
        Scopes.Remove(scope);
        if (scope.Environment is not null) _deleted.Add(scope);
        SelectedScope = Scopes[Math.Min(index, Scopes.Count - 1)];
        IsDirty = true;
    }

    private bool EnvironmentNameTaken(string name, VariableScopeViewModel? except)
        => Scopes.Any(s => s.IsEnvironment && s != except && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    private bool CanAddVariable() => SelectedScope is not null;

    [RelayCommand(CanExecute = nameof(CanAddVariable))]
    private void AddVariable()
    {
        if (SelectedScope is not { } scope) return;
        SelectedRow = AddRow(scope, string.Empty, string.Empty, false);
    }

    private bool CanRemoveVariable() => SelectedRow is not null;

    [RelayCommand(CanExecute = nameof(CanRemoveVariable))]
    private void RemoveVariable()
    {
        if (SelectedScope is not { } scope || SelectedRow is not { } row) return;
        row.PropertyChanged -= OnRowChanged;
        scope.Rows.Remove(row);
        SelectedRow = null;
    }

    /// <summary>Kiểm tra tên trùng/rỗng; trả thông báo lỗi đầu tiên.</summary>
    private string? Validate()
    {
        foreach (VariableScopeViewModel scope in Scopes)
        {
            if (scope.IsEnvironment && string.IsNullOrWhiteSpace(scope.Name)) return _loc["Env.ErrorEmptyEnvironment"];
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (VariableRowViewModel row in scope.Rows)
            {
                string name = row.Name.Trim();
                if (name.Length == 0)
                {
                    if (row.Value.Length > 0) return _loc.Format("Env.ErrorEmptyName", scope.DisplayName);
                    continue;
                }
                if (name.Contains("{{", StringComparison.Ordinal) || name.Contains("}}", StringComparison.Ordinal))
                    return _loc.Format("Env.ErrorBadName", name);
                if (!names.Add(name)) return _loc.Format("Env.ErrorDuplicateVariable", name, scope.DisplayName);
            }
        }
        return null;
    }

    /// <summary>Ghi mọi thay đổi; cửa sổ đóng sau khi lưu xong (object mới tạo chưa gắn lại vào ViewModel).</summary>
    /// <returns>true nếu lưu xong.</returns>
    public bool Save()
    {
        if (Validate() is { } error)
        {
            _dialogs.ShowError(error);
            return false;
        }
        try
        {
            WriteAll();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError(_loc.Format("Error.Save", ex.Message));
            return false;
        }
        HasSaved = true;
        IsDirty = false;
        return true;
    }

    private void WriteAll()
    {
        SecretSettings secrets = _workspace.Secrets;
        bool hadSecrets = secrets.Variables.Count > 0 || secrets.Environments.Count > 0;

        foreach (VariableScopeViewModel scope in _deleted)
        {
            _store.DeleteEnvironment(scope.Environment!);
            _workspace.Environments.Remove(scope.Environment!);
            secrets.Environments.Remove(scope.OriginalName!);
        }
        _deleted.Clear();

        foreach (VariableScopeViewModel scope in Scopes)
        {
            Dictionary<string, string> values = scope.Collect(false);
            switch (scope.Kind)
            {
                case VariableScopeKind.Workspace:
                    if (!SameContent(_workspace.Settings.Variables, values))
                    {
                        _workspace.Settings.Variables = values;
                        _store.SaveSettings(_workspace.Settings);
                    }
                    secrets.Variables = scope.Collect(true);
                    break;
                case VariableScopeKind.Environment:
                    SaveEnvironment(scope, values, secrets);
                    break;
                case VariableScopeKind.Folder:
                    // Chỉ ghi folder có đổi, để không đẻ _folder.yaml cho mọi thư mục.
                    if (!SameContent(scope.Folder!.Settings.Variables, values))
                    {
                        scope.Folder.Settings.Variables = values;
                        _store.SaveFolderSettings(scope.Folder);
                    }
                    break;
            }
        }

        if (hadSecrets || secrets.Variables.Count > 0 || secrets.Environments.Count > 0)
            _store.SaveSecrets(secrets);
    }

    private void SaveEnvironment(VariableScopeViewModel scope, Dictionary<string, string> values, SecretSettings secrets)
    {
        string name = scope.Name.Trim();
        EnvironmentSettings env = scope.Environment ?? new EnvironmentSettings { Name = name };
        env.Variables = values;
        if (scope.Environment is null)
        {
            _store.SaveEnvironment(env);
            _workspace.Environments.Add(env);
        }
        else if (scope.OriginalName != name)
        {
            _store.RenameEnvironment(env, name);
        }
        else
        {
            _store.SaveEnvironment(env);
        }
        if (scope.OriginalName is not null) secrets.Environments.Remove(scope.OriginalName);
        Dictionary<string, string> secretValues = scope.Collect(true);
        if (secretValues.Count > 0) secrets.Environments[name] = secretValues;
        else secrets.Environments.Remove(name);
    }

    private static bool SameContent(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b)
        => a.Count == b.Count && a.SequenceEqual(b);

    /// <summary>Hỏi khi đóng cửa sổ còn sửa chưa lưu.</summary>
    /// <returns>true nếu được đóng.</returns>
    public bool ConfirmClose() => !IsDirty || _dialogs.Confirm(_loc["Env.ConfirmDiscard"]);

    public void Dispose() => _loc.CultureChanged -= OnCultureChanged;
}
