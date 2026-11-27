using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Wpf.Enums;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Một nhóm biến (workspace, một environment, hoặc một folder) trong cửa sổ sửa environment.</summary>
public partial class VariableScopeViewModel : ObservableObject
{
    private readonly string? _folderPath;

    private VariableScopeViewModel(VariableScopeKind kind, EnvironmentSettings? environment, WorkspaceFolder? folder, string? folderPath)
    {
        Kind = kind;
        Environment = environment;
        Folder = folder;
        _folderPath = folderPath;
        OriginalName = environment?.Name;
        _name = environment?.Name ?? string.Empty;
    }

    public static VariableScopeViewModel ForWorkspace() => new(VariableScopeKind.Workspace, null, null, null);

    /// <param name="environment">null với environment mới (chưa có file).</param>
    public static VariableScopeViewModel ForEnvironment(EnvironmentSettings? environment, string name)
        => new(VariableScopeKind.Environment, environment, null, null) { Name = name };

    public static VariableScopeViewModel ForFolder(WorkspaceFolder folder, string relativePath)
        => new(VariableScopeKind.Folder, null, folder, relativePath);

    public VariableScopeKind Kind { get; }

    /// <summary>Environment đã có trên đĩa; null nếu là environment mới hoặc không phải environment.</summary>
    public EnvironmentSettings? Environment { get; }

    public WorkspaceFolder? Folder { get; }

    /// <summary>Tên environment lúc mở cửa sổ (để biết có đổi tên và chuyển secret theo).</summary>
    public string? OriginalName { get; }

    public bool CanHaveSecrets => Kind != VariableScopeKind.Folder;

    public bool IsEnvironment => Kind == VariableScopeKind.Environment;

    public ObservableCollection<VariableRowViewModel> Rows { get; } = new();

    /// <summary>Tên environment (chỉ dùng với <see cref="VariableScopeKind.Environment"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string _name;

    public string DisplayName => Kind switch
    {
        VariableScopeKind.Workspace => LocalizationManager.Instance["Env.WorkspaceScope"],
        VariableScopeKind.Folder => LocalizationManager.Instance.Format("Env.FolderScope", _folderPath),
        _ => Name,
    };

    /// <summary>Gọi khi đổi ngôn ngữ (tên workspace/folder là chuỗi dịch).</summary>
    public void RefreshTexts() => OnPropertyChanged(nameof(DisplayName));

    public Dictionary<string, string> Collect(bool secret) => Rows
        .Where(r => r.IsSecret == secret && r.Name.Trim().Length > 0)
        .ToDictionary(r => r.Name.Trim(), r => r.Value, StringComparer.Ordinal);
}
