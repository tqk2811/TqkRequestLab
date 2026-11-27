using System.ComponentModel;
using ModelContextProtocol.Server;

namespace TqkRequestLab.Tests.McpServer;

[McpServerResourceType]
public sealed class SampleResources
{
    [McpServerResource(UriTemplate = "test://readme", Name = "readme", MimeType = "text/plain"), Description("A static readme.")]
    public static string Readme() => "hello from resource";
}
