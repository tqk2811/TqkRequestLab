using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;
using TqkRequestLab.McpHost.Tools;

namespace TqkRequestLab.McpHost;

/// <summary>
/// MCP server Streamable HTTP nhúng trong app, chỉ nghe trên 127.0.0.1, endpoint <c>/mcp</c>.
/// Mọi request phải có <c>Authorization: Bearer &lt;token&gt;</c> (chặn trang web trong trình duyệt gọi vào localhost).
/// Không sở hữu <see cref="IWorkspaceController"/>/<see cref="IChangeApprover"/>; sở hữu web host đang chạy.
/// Start/Stop gọi tuần tự từ một thread (UI thread của app).
/// </summary>
public sealed class McpHostServer : IAsyncDisposable
{
    public const string EndpointPath = "/mcp";

    private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(3);

    private readonly IWorkspaceController _controller;
    private readonly IChangeApprover _approver;
    private WebApplication? _app;

    public McpHostServer(IWorkspaceController controller, IChangeApprover approver)
    {
        _controller = controller;
        _approver = approver;
    }

    public bool IsRunning => _app is not null;

    /// <summary>Địa chỉ endpoint khi đang chạy, vd <c>http://127.0.0.1:47821/mcp</c>.</summary>
    public Uri? Endpoint { get; private set; }

    /// <summary>Bật server (đang chạy thì tắt rồi bật lại theo cấu hình mới).</summary>
    /// <exception cref="IOException">Cổng đang bị chiếm.</exception>
    public async Task StartAsync(McpHostOptions options, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(options.Token)) throw new ArgumentException("Token is empty.", nameof(options));
        if (options.Port is < 0 or > 65535) throw new ArgumentOutOfRangeException(nameof(options), "Port must be 0-65535.");
        await StopAsync();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, options.Port));
        builder.Services.AddSingleton(_controller);
        builder.Services.AddSingleton(_approver);
        builder.Services.AddSingleton<ToolRunner>();
        builder.Services.AddMcpServer(o => o.ServerInfo = new ModelContextProtocol.Protocol.Implementation
            {
                Name = "TqkRequestLab",
                Version = typeof(McpHostServer).Assembly.GetName().Version?.ToString() ?? "1.0",
            })
            .WithHttpTransport()
            .WithTools<WorkspaceReadTools>()
            .WithTools<SendTools>()
            .WithTools<EditTools>()
            .WithTools<ImportTools>()
            .WithTools<GitTools>();

        WebApplication app = builder.Build();
        byte[] expected = Encoding.UTF8.GetBytes("Bearer " + options.Token);
        app.Use(async (context, next) =>
        {
            if (!IsAuthorized(context.Request, expected))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = "Bearer";
                return;
            }
            await next(context);
        });
        app.MapMcp(EndpointPath);
        try
        {
            await app.StartAsync(cancellationToken);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
        string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        Endpoint = new Uri(address.TrimEnd('/') + EndpointPath);
        _app = app;
    }

    public async Task StopAsync()
    {
        WebApplication? app = _app;
        if (app is null) return;
        _app = null;
        Endpoint = null;
        using CancellationTokenSource cts = new(_stopTimeout);
        try
        {
            await app.StopAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Hết hạn chờ phiên đang mở (stream SSE của client): bỏ, dispose bên dưới đóng hẳn.
        }
        await app.DisposeAsync();
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    /// <summary>So token thời gian hằng (không lộ độ dài khớp qua thời gian phản hồi).</summary>
    private static bool IsAuthorized(HttpRequest request, byte[] expected)
    {
        string? header = request.Headers.Authorization;
        if (header is null) return false;
        byte[] actual = Encoding.UTF8.GetBytes(header.Trim());
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>Token ngẫu nhiên 256 bit dạng base64url.</summary>
    public static string GenerateToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
