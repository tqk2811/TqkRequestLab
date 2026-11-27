using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using LibGit2Sharp;

namespace TqkRequestLab.Git;

/// <summary>
/// Lấy credential HTTPS qua <c>git credential fill</c>, tức credential helper đã cấu hình của máy
/// (Git Credential Manager trên Windows). Không có git CLI thì trả null để LibGit2Sharp thử không credential.
/// </summary>
internal sealed class GitCredentialHelper
{
    private static readonly TimeSpan HelperTimeout = TimeSpan.FromMinutes(2);

    private readonly string _workingDirectory;

    public GitCredentialHelper(string workingDirectory)
    {
        _workingDirectory = workingDirectory;
    }

    /// <summary>Credential của lần gọi cuối, để báo <c>approve</c>/<c>reject</c> sau khi biết đúng sai.</summary>
    public string? LastRequest { get; private set; }

    public Credentials Provide(string url, string? usernameFromUrl, SupportedCredentialTypes types)
    {
        if (!types.HasFlag(SupportedCredentialTypes.UsernamePassword) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return new DefaultCredentials();
        StringBuilder input = new();
        input.Append("protocol=").Append(uri.Scheme).Append('\n');
        input.Append("host=").Append(uri.IsDefaultPort ? uri.Host : uri.Host + ":" + uri.Port).Append('\n');
        if (uri.AbsolutePath.Length > 1) input.Append("path=").Append(uri.AbsolutePath.TrimStart('/')).Append('\n');
        if (!string.IsNullOrEmpty(usernameFromUrl)) input.Append("username=").Append(usernameFromUrl).Append('\n');
        string? output = RunGit("credential fill", input.Append('\n').ToString());
        if (output is null) return new DefaultCredentials();
        Dictionary<string, string> values = Parse(output);
        if (!values.TryGetValue("username", out string? user) || !values.TryGetValue("password", out string? password))
            return new DefaultCredentials();
        LastRequest = output;
        return new UsernamePasswordCredentials { Username = user, Password = password };
    }

    /// <summary>Báo helper credential vừa dùng là đúng (lưu lại) hoặc sai (xoá).</summary>
    public void Report(bool success)
    {
        if (LastRequest is null) return;
        RunGit(success ? "credential approve" : "credential reject", LastRequest + "\n");
        LastRequest = null;
    }

    private string? RunGit(string arguments, string input)
    {
        try
        {
            ProcessStartInfo info = new("git", arguments)
            {
                WorkingDirectory = _workingDirectory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            // Chỉ chạy helper đã cấu hình, không hỏi trên terminal (app không có terminal).
            info.Environment["GIT_TERMINAL_PROMPT"] = "0";
            using Process process = Process.Start(info)!;
            process.StandardInput.Write(input);
            process.StandardInput.Close();
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(HelperTimeout))
            {
                process.Kill(true);
                return null;
            }
            return process.ExitCode == 0 ? stdout.Result : null;
        }
        catch (Win32Exception)
        {
            return null; // không có git trong PATH
        }
    }

    private static Dictionary<string, string> Parse(string output)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        foreach (string line in output.Split('\n'))
        {
            int eq = line.IndexOf('=');
            if (eq > 0) values[line[..eq]] = line[(eq + 1)..].TrimEnd('\r');
        }
        return values;
    }
}
