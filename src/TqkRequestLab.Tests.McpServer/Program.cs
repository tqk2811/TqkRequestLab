using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TqkRequestLab.Tests.McpServer;

// stdout là kênh JSON-RPC nên log phải ra stderr.
HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<SampleTools>()
    .WithResources<SampleResources>()
    .WithPrompts<SamplePrompts>();
await Console.Error.WriteLineAsync("sample server starting");
await builder.Build().RunAsync();
