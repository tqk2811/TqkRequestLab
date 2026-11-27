namespace TqkRequestLab.Storage;

/// <summary>Tên file/thư mục cố định trong một workspace.</summary>
public static class WorkspaceLayout
{
    public const string WorkspaceFile = "workspace.yaml";
    public const string EnvironmentsDirectory = "environments";
    public const string RequestsDirectory = "requests";
    public const string FolderFile = "_folder.yaml";
    public const string RequestFileSuffix = ".req.yaml";
    public const string GrpcFileSuffix = ".grpc.yaml";
    public const string McpFileSuffix = ".mcp.yaml";
    public const string WebSocketFileSuffix = ".ws.yaml";
    public const string SseFileSuffix = ".sse.yaml";
    public const string GraphQlFileSuffix = ".gql.yaml";

    /// <summary>Thư mục gốc chứa request gRPC (và <c>protos/</c>); hiện trong cây như một folder con của gốc.</summary>
    public const string GrpcDirectory = "grpc";

    /// <summary>Thư mục <c>.proto</c> bên trong <see cref="GrpcDirectory"/>; không coi là folder request.</summary>
    public const string ProtosDirectory = "protos";

    /// <summary>Thư mục gốc chứa request MCP; hiện trong cây như một folder con của gốc.</summary>
    public const string McpDirectory = "mcp";
    public const string SecretsFile = ".secrets.local.yaml";
    public const string LocalDataDirectory = ".trl";
    public const string GitIgnoreFile = ".gitignore";
    public const string YamlExtension = ".yaml";
}
