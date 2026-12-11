using FluentAssertions;
using Precisio.Core.Settings;

namespace Precisio.Core.Tests.Settings;

public class LanguagesTests
{
    [Theory]
    [InlineData(LanguageChoice.Indonesian, AppLanguage.Indonesian)]
    [InlineData(LanguageChoice.English, AppLanguage.English)]
    public void A_chosen_language_ignores_Windows(LanguageChoice choice, AppLanguage expected)
    {
        Languages.Resolve(choice, ["en-US"]).Should().Be(expected);
        Languages.Resolve(choice, ["id-ID"]).Should().Be(expected);
    }

    [Theory]
    [InlineData("id-ID", AppLanguage.Indonesian)]
    [InlineData("en-US", AppLanguage.English)]
    [InlineData("en-GB id-ID", AppLanguage.English)]
    [InlineData("id-ID en-US", AppLanguage.Indonesian)]
    public void Following_Windows_takes_the_first_language_Precisio_has(string windows, AppLanguage expected)
    {
        Languages.Resolve(LanguageChoice.System, windows.Split(' ')).Should().Be(expected);
    }

    [Fact]
    public void Languages_Precisio_does_not_have_are_skipped()
    {
        Languages.Resolve(LanguageChoice.System, ["de-DE", "id-ID", "en-US"]).Should().Be(AppLanguage.Indonesian);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("in-ID")]
    [InlineData("ID-id")]
    public void Indonesian_is_known_by_its_tag_without_region_by_the_old_code_and_in_any_case(string tag)
    {
        Languages.Resolve(LanguageChoice.System, [tag]).Should().Be(AppLanguage.Indonesian);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("de-DE ja-JP")]
    [InlineData("")]
    [InlineData("ind-x eng")]
    public void Without_Indonesian_or_English_in_Windows_it_is_English(string windows)
    {
        string[] tags = windows == "none" ? [] : windows.Split(' ');
        Languages.Resolve(LanguageChoice.System, tags).Should().Be(AppLanguage.English);
    }
}
