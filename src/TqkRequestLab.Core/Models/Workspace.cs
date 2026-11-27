namespace TqkRequestLab.Core.Models;

/// <summary>Toàn bộ workspace đã nạp vào bộ nhớ.</summary>
public class Workspace
{
    public required string RootPath { get; init; }

    public required WorkspaceSettings Settings { get; set; }

    /// <summary>Theo thứ tự tên file.</summary>
    public List<EnvironmentSettings> Environments { get; } = new();

    public SecretSettings Secrets { get; set; } = new();

    public required WorkspaceFolder Requests { get; set; }

    public IEnumerable<WorkspaceRequest> EnumerateRequests()
    {
        Stack<WorkspaceFolder> stack = new();
        stack.Push(Requests);
        while (stack.Count > 0)
        {
            WorkspaceFolder f = stack.Pop();
            foreach (WorkspaceRequest r in f.Requests) yield return r;
            for (int i = f.Folders.Count - 1; i >= 0; i--) stack.Push(f.Folders[i]);
        }
    }
}
