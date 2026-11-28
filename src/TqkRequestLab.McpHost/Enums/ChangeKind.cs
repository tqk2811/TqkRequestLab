namespace TqkRequestLab.McpHost.Enums;

/// <summary>Loại thay đổi AI muốn làm, để hỏi người dùng trước khi làm (giao diện dịch theo từng giá trị).</summary>
public enum ChangeKind
{
    CreateRequest,
    UpdateRequest,
    DeleteRequest,
    CreateFolder,
    RenameFolder,
    DeleteFolder,
    UpsertEnvironment,
    DeleteEnvironment,
    UpdateWorkspaceVariables,
    Import,
    GitCommit,
}
