using System.ComponentModel;
using ModelContextProtocol.Server;

namespace TqkRequestLab.Tests.McpServer;

[McpServerPromptType]
public sealed class SamplePrompts
{
    [McpServerPrompt(Name = "greet"), Description("Greets someone.")]
    public static string Greet([Description("Who to greet")] string name) => $"Please greet {name}.";
}
