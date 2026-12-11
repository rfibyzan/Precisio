using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;

namespace Precisio.Core.Tests.Settings;

/// <summary>
/// The UI text lives in Precisio.App's resource files, one per language. Every key must be in each of them, with the
/// same placeholders, or a missing or broken translation only shows up when someone opens that screen.
/// </summary>
public partial class ResourceFilesTests
{
    private static readonly string Resources = Path.Combine(RepositoryRoot(), "src", "Precisio.App", "Resources");

    private static readonly Dictionary<string, string> Indonesian = Read("Strings.resx");
    private static readonly Dictionary<string, string> English = Read("Strings.en.resx");

    [Fact]
    public void Both_languages_have_the_same_keys()
    {
        English.Keys.Should().BeEquivalentTo(Indonesian.Keys);
    }

    [Fact]
    public void No_text_is_empty()
    {
        Indonesian.Concat(English).Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => entry.Key)
            .Should().BeEmpty();
    }

    [Fact]
    public void Each_text_has_the_same_placeholders_in_both_languages()
    {
        var mismatched = Indonesian.Keys.Where(English.ContainsKey)
            .Where(key => !Placeholders(Indonesian[key]).SetEquals(Placeholders(English[key])));

        mismatched.Should().BeEmpty();
    }

    [Fact]
    public void Each_singular_has_its_plural_with_the_same_placeholders()
    {
        foreach (string one in Indonesian.Keys.Where(key => key.EndsWith("One", StringComparison.Ordinal)))
        {
            string other = one[..^3];
            Indonesian.Should().ContainKey(other, $"{one} is the singular of it");
            Placeholders(Indonesian[one]).Should().BeEquivalentTo(Placeholders(Indonesian[other]), one);
        }
    }

    [Theory]
    [InlineData("DecimalSeparator")]
    [InlineData("GroupSeparator")]
    public void Separators_are_one_character_and_differ_between_the_languages(string key)
    {
        Indonesian[key].Should().HaveLength(1);
        English[key].Should().HaveLength(1).And.NotBe(Indonesian[key]);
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
