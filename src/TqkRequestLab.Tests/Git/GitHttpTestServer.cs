using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace TqkRequestLab.Tests.Git;

/// <summary>
/// Git smart HTTP giả: Kestrel chuyển request cho <c>git http-backend</c> (CGI) phục vụ các repo bare trong <see cref="Root"/>.
/// Khác transport local của libgit2, server thật chạy hook và trả trạng thái từng ref (để thử push bị từ chối).
/// <see cref="RequireAuth"/> thì mọi request bị trả 401 Basic.
/// </summary>
public sealed class GitHttpTestServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private GitHttpTestServer(WebApplication app, string root)
    {
        _app = app;
        Root = root;
    }

    public string Root { get; }

    public string Address { get; private set; } = string.Empty;

    public bool RequireAuth { get; set; }

    public static async Task<GitHttpTestServer> StartAsync(string root)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        WebApplication app = builder.Build();
        GitHttpTestServer self = new(app, root);
        app.Run(self.HandleAsync);
        await app.StartAsync();
        self.Address = app.Urls.First();
        return self;
    }

    private async Task HandleAsync(HttpContext ctx)
    {
        if (RequireAuth)
        {
            ctx.Response.StatusCode = 401;
            ctx.Response.Headers.WWWAuthenticate = "Basic realm=\"test\"";
            return;
        }
        ProcessStartInfo info = new("git", "http-backend")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        info.Environment["GIT_PROJECT_ROOT"] = Root;
        info.Environment["GIT_HTTP_EXPORT_ALL"] = "1";
        info.Environment["REMOTE_USER"] = "test";
        info.Environment["REMOTE_ADDR"] = "127.0.0.1";
        info.Environment["PATH_INFO"] = ctx.Request.Path.Value ?? "/";
        info.Environment["REQUEST_METHOD"] = ctx.Request.Method;
        info.Environment["QUERY_STRING"] = ctx.Request.QueryString.Value?.TrimStart('?') ?? "";
        info.Environment["CONTENT_TYPE"] = ctx.Request.ContentType ?? "";
        info.Environment["HTTP_CONTENT_ENCODING"] = ctx.Request.Headers.ContentEncoding.ToString();
        info.Environment["GIT_PROTOCOL"] = ctx.Request.Headers["Git-Protocol"].ToString();
        using Process process = Process.Start(info)!;
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        await ctx.Request.Body.CopyToAsync(process.StandardInput.BaseStream);
        process.StandardInput.Close();
        using MemoryStream output = new();
        await process.StandardOutput.BaseStream.CopyToAsync(output);
        await process.WaitForExitAsync();
        await stderr;

        byte[] bytes = output.ToArray();
        int split = IndexOf(bytes, "\r\n\r\n"u8, out int sepLength);
        if (split < 0) split = IndexOf(bytes, "\n\n"u8, out sepLength);
        string head = Encoding.ASCII.GetString(bytes, 0, Math.Max(split, 0));
        foreach (string line in head.Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon <= 0) continue;
            string name = line[..colon].Trim(), value = line[(colon + 1)..].Trim();
            if (name.Equals("Status", StringComparison.OrdinalIgnoreCase)) ctx.Response.StatusCode = int.Parse(value.Split(' ')[0]);
            else ctx.Response.Headers[name] = value;
        }
        int start = split < 0 ? 0 : split + sepLength;
        await ctx.Response.Body.WriteAsync(bytes.AsMemory(start));
    }

    private static int IndexOf(byte[] data, ReadOnlySpan<byte> pattern, out int length)
    {
        length = pattern.Length;
        return data.AsSpan().IndexOf(pattern);
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
