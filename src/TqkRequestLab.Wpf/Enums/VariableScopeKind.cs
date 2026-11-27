namespace TqkRequestLab.Wpf.Enums;

/// <summary>Nơi chứa một nhóm biến trong cửa sổ sửa environment.</summary>
public enum VariableScopeKind
{
    /// <summary><c>workspace.yaml</c> (secret: <c>.secrets.local.yaml</c> mục chung).</summary>
    Workspace,

    /// <summary>Một file trong <c>environments/</c> (secret: <c>.secrets.local.yaml</c> theo tên environment).</summary>
    Environment,

    /// <summary><c>_folder.yaml</c> của một folder; không có secret riêng theo folder.</summary>
    Folder,
}
