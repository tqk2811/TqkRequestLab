using System.ComponentModel;
using ModelContextProtocol.Server;

namespace TqkRequestLab.Tests.McpServer;

[McpServerToolType]
public sealed class SampleTools
{
    [McpServerTool(Name = "echo"), Description("Echo the text back.")]
    public static string Echo([Description("Text to echo")] string text, int repeat = 1)
        => string.Concat(Enumerable.Repeat(text, Math.Max(1, repeat)));

    [McpServerTool(Name = "add"), Description("Add two numbers.")]
    public static double Add(double a, double b) => a + b;

    [McpServerTool(Name = "fail"), Description("Always throws.")]
    public static string Fail() => throw new InvalidOperationException("boom");

    [McpServerTool(Name = "slow"), Description("Waits a few seconds, for cancel/disconnect tests.")]
    public static async Task<string> Slow(CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
        return "done";
    }
}
