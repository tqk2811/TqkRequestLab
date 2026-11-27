using System.Diagnostics;
using TqkRequestLab.Protocols.Grpc;

namespace TqkRequestLab.Tests.Grpc;

public class ImportPathFileSystemTests
{
    /// <summary>Junction không cần quyền admin/developer mode như symlink.</summary>
    private static void CreateJunction(string link, string target)
    {
        using Process p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    [Fact]
    public void JunctionPointingOutside_IsTreatedAsMissing()
    {
        if (!OperatingSystem.IsWindows()) return;
        using TempDirectory dir = new();
        string root = dir.Combine("protos");
        string outside = dir.Combine("outside");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.proto"), "syntax = \"proto3\";");
        File.WriteAllText(Path.Combine(root, "ok.proto"), "syntax = \"proto3\";");
        CreateJunction(Path.Combine(root, "link"), outside);

        ImportPathFileSystem fs = new(root);

        Assert.True(fs.Exists(Path.Combine(root, "ok.proto")));
        Assert.False(fs.Exists(Path.Combine(root, "link", "secret.proto")));
        Assert.Null(fs.OpenText(Path.Combine(root, "link", "secret.proto")));
    }

    [Fact]
    public void JunctionPointingInside_IsAllowed()
    {
        if (!OperatingSystem.IsWindows()) return;
        using TempDirectory dir = new();
        string root = dir.Combine("protos");
        Directory.CreateDirectory(Path.Combine(root, "real"));
        File.WriteAllText(Path.Combine(root, "real", "a.proto"), "syntax = \"proto3\";");
        CreateJunction(Path.Combine(root, "alias"), Path.Combine(root, "real"));

        Assert.True(new ImportPathFileSystem(root).Exists(Path.Combine(root, "alias", "a.proto")));
    }
}
