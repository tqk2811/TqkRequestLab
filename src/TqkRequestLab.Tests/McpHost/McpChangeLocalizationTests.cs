using System.Xml.Linq;
using TqkRequestLab.McpHost.Enums;

namespace TqkRequestLab.Tests.McpHost;

/// <summary>Mỗi <see cref="ChangeKind"/> phải có câu xác nhận đã dịch (<c>Mcp.Change.&lt;Kind&gt;</c>), không thì hộp thoại hiện khoá trần.</summary>
public class McpChangeLocalizationTests
{
    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.vi.resx")]
    public void EveryChangeKindHasConfirmationText(string fileName)
    {
        HashSet<string> keys = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "WpfResources", fileName))
            .Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet();

        Assert.All(Enum.GetValues<ChangeKind>(), kind => Assert.Contains("Mcp.Change." + kind, keys));
    }
}
