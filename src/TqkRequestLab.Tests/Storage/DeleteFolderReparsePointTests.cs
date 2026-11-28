using System.Diagnostics;
using TqkRequestLab.Storage;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Tests.Storage;

/// <summary>Xoá folder có junction trỏ ra ngoài: không được đụng (bỏ ReadOnly, xoá) file ở đích của junction.</summary>
public class DeleteFolderReparsePointTests
{
    [Fact]
    public void DeleteFolder_DoesNotFollowJunction()
    {
        if (!OperatingSystem.IsWindows()) return;
        using TempDirectory dir = new();
        dir.Write("outside/keep.txt", "x");
        string outsideFile = dir.Combine("outside", "keep.txt");
        File.SetAttributes(outsideFile, FileAttributes.ReadOnly);

        WorkspaceStore store = new(dir.Combine("ws"));
        store.Initialize();
        Workspace workspace = store.Load();
        WorkspaceFolder folder = store.CreateFolder(workspace.Requests, "Sub");
        CreateJunction(Path.Combine(folder.DirectoryPath, "link"), dir.Combine("outside"));

        store.DeleteFolder(folder);

        Assert.False(Directory.Exists(folder.DirectoryPath));
        Assert.True(File.Exists(outsideFile));
        Assert.True(File.GetAttributes(outsideFile).HasFlag(FileAttributes.ReadOnly));
        File.SetAttributes(outsideFile, FileAttributes.Normal);
    }

    /// <summary>Junction (mklink /J) không cần quyền admin hay Developer Mode như symlink.</summary>
    private static void CreateJunction(string link, string target)
    {
        using Process process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
