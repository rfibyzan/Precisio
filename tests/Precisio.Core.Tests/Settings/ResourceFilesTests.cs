using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;

namespace Precisio.Core.Tests.Settings;

/// <summary>
/// The UI text lives in one resource file in Precisio.App, in English. An empty text or a singular with other
/// placeholders than its plural only shows up when someone opens that screen.
/// </summary>
public partial class ResourceFilesTests
{
    private static readonly string Resources = Path.Combine(RepositoryRoot(), "src", "Precisio.App", "Resources");

    private static readonly Dictionary<string, string> Texts = Read("Strings.resx");

    [Fact]
    public void The_text_comes_in_English_only()
    {
        Directory.GetFiles(Resources, "*.resx").Select(Path.GetFileName).Should().Equal("Strings.resx");
        Texts["TitleSettings"].Should().Be("Settings");
    }

    [Fact]
    public void No_text_is_empty()
    {
        Texts.Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => entry.Key).Should().BeEmpty();
    }

    [Fact]
    public void Each_singular_has_its_plural_with_the_same_placeholders()
    {
        foreach (string one in Texts.Keys.Where(key => key.EndsWith("One", StringComparison.Ordinal)))
        {
            string other = one[..^3];
            Texts.Should().ContainKey(other, $"{one} is the singular of it");
            Placeholders(Texts[one]).Should().BeEquivalentTo(Placeholders(Texts[other]), one);
        }
    }

    private static HashSet<string> Placeholders(string text) =>
        [.. PlaceholderPattern().Matches(text).Select(match => match.Value)];

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceholderPattern();

    private static Dictionary<string, string> Read(string file) =>
        XDocument.Load(Path.Combine(Resources, file)).Root!.Elements("data")
            .ToDictionary(data => (string)data.Attribute("name")!, data => (string?)data.Element("value") ?? "");

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Precisio.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Precisio.sln not found above the test output.");
    }
}
