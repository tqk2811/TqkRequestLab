namespace TqkRequestLab.Storage;

/// <summary>Tên file/thư mục cố định trong một workspace.</summary>
public static class WorkspaceLayout
{
    public const string WorkspaceFile = "workspace.yaml";
    public const string EnvironmentsDirectory = "environments";
    public const string RequestsDirectory = "requests";
    public const string FolderFile = "_folder.yaml";
    public const string RequestFileSuffix = ".req.yaml";
    public const string SecretsFile = ".secrets.local.yaml";
    public const string LocalDataDirectory = ".trl";
    public const string GitIgnoreFile = ".gitignore";
    public const string YamlExtension = ".yaml";
}
