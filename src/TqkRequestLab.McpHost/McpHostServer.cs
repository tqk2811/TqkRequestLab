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
/// Mọi request phải có <c>Authorization: Bearer &lt;token&gt;</c> (chặn trang web trong trình duyệt gọi vào localhost),
/// <c>Host</c> là <c>127.0.0.1</c>/<c>localhost</c> đúng cổng đang nghe (chặn DNS rebinding) và nếu có <c>Origin</c> thì phải là loopback.
/// Không sở hữu <see cref="IWorkspaceController"/>/<see cref="IChangeApprover"/>; sở hữu web host đang chạy.
/// Start/Stop gọi tuần tự từ một thread (UI thread của app); Dispose có thể gọi từ thread khác lúc thoát app,
/// kể cả khi Start đang chạy dở (Start xong sẽ tự dừng lại).
/// </summary>
public sealed class McpHostServer : IAsyncDisposable
{
    public const string EndpointPath = "/mcp";

    private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(3);

    /// <summary>Lúc thoát app không chờ lâu phiên SSE của client: dừng gần như ngay.</summary>
    private static readonly TimeSpan _disposeStopTimeout = TimeSpan.FromMilliseconds(500);

    private readonly IWorkspaceController _controller;
    private readonly IChangeApprover _approver;
    private volatile WebApplication? _app;
    private volatile bool _disposed;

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
        ObjectDisposedException.ThrowIf(_disposed, this);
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
        byte[] expected = Encoding.UTF8.GetBytes(options.Token);
        app.Use(async (context, next) =>
        {
            if (!IsAllowedHost(context) || !IsAllowedOrigin(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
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
        if (_disposed)
        {
            // Dispose chạy trong lúc đang khởi động (thấy _app còn null nên không dừng gì): tự dừng, không để server sống sau khi thoát.
            await StopCoreAsync(_disposeStopTimeout);
            throw new ObjectDisposedException(nameof(McpHostServer));
        }
    }

    public Task StopAsync() => StopCoreAsync(_stopTimeout);

    private async Task StopCoreAsync(TimeSpan timeout)
    {
        WebApplication? app = Interlocked.Exchange(ref _app, null);
        if (app is null) return;
        Endpoint = null;
        using CancellationTokenSource cts = new(timeout);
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

    public ValueTask DisposeAsync()
    {
        _disposed = true;
        return new(StopCoreAsync(_disposeStopTimeout));
    }

    /// <summary>Scheme <c>Bearer</c> không phân biệt hoa thường; token so thời gian hằng (không lộ độ dài khớp qua thời gian phản hồi).</summary>
    private static bool IsAuthorized(HttpRequest request, byte[] expectedToken)
    {
        string? header = request.Headers.Authorization;
        if (header is null) return false;
        header = header.Trim();
        const string scheme = "Bearer ";
        if (!header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) return false;
        byte[] actual = Encoding.UTF8.GetBytes(header[scheme.Length..].Trim());
        return CryptographicOperations.FixedTimeEquals(actual, expectedToken);
    }

    /// <summary>Host phải là tên loopback và đúng cổng server đang nghe.</summary>
    private static bool IsAllowedHost(HttpContext context)
    {
        HostString host = context.Request.Host;
        if (!host.HasValue || host.Port != context.Connection.LocalPort) return false;
        return host.Host.Equals("127.0.0.1", StringComparison.Ordinal) || host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Không có <c>Origin</c> (client không phải trình duyệt) thì cho qua; có thì phải là trang trên loopback.</summary>
    private static bool IsAllowedOrigin(HttpRequest request)
    {
        string? origin = request.Headers.Origin;
        if (string.IsNullOrEmpty(origin)) return true;
        return Uri.TryCreate(origin, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && (uri.IsLoopback || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Token ngẫu nhiên 256 bit dạng base64url.</summary>
    public static string GenerateToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
