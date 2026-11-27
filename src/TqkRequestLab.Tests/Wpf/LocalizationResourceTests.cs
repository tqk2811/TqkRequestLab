using System.Xml.Linq;

namespace TqkRequestLab.Tests.Wpf;

/// <summary>
/// Kiểm file chuỗi giao diện của project WPF (đọc thẳng file .resx, không tham chiếu project WPF để test vẫn chạy net10.0).
/// Thiếu khoá ở bản dịch thì giao diện im lặng rơi về tiếng Anh, nên chặn bằng test.
/// </summary>
public class LocalizationResourceTests
{
    /// <summary>File .resx được csproj chép sang output (CallerFilePath bị PathMap đổi nên không dùng được).</summary>
    private static string ResourcesDir() => Path.Combine(AppContext.BaseDirectory, "WpfResources");

    private static Dictionary<string, string> Load(string fileName)
        => XDocument.Load(Path.Combine(ResourcesDir(), fileName))
            .Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? string.Empty);

    [Fact]
    public void VietnameseHasSameKeysAsEnglish_AndNoEmptyValues()
    {
        Dictionary<string, string> en = Load("Strings.resx");
        Dictionary<string, string> vi = Load("Strings.vi.resx");

        Assert.Empty(en.Keys.Except(vi.Keys));
        Assert.Empty(vi.Keys.Except(en.Keys));
        Assert.DoesNotContain(en, x => string.IsNullOrWhiteSpace(x.Value));
        Assert.DoesNotContain(vi, x => string.IsNullOrWhiteSpace(x.Value));
    }

    [Theory]
    [InlineData("Theme.System")]
    [InlineData("Theme.Light")]
    [InlineData("Theme.Dark")]
    [InlineData("Language.en")]
    [InlineData("Language.vi")]
    public void OptionLabelsExist(string key) => Assert.Contains(key, Load("Strings.resx").Keys);

    [Fact]
    public void FormatPlaceholdersMatchBetweenLanguages()
    {
        Dictionary<string, string> en = Load("Strings.resx");
        Dictionary<string, string> vi = Load("Strings.vi.resx");
        foreach ((string key, string value) in en)
        {
            for (int i = 0; i < 5; i++)
                Assert.True(value.Contains($"{{{i}}}") == vi[key].Contains($"{{{i}}}"), $"Placeholder {{{i}}} mismatch in '{key}'.");
        }
    }
}
