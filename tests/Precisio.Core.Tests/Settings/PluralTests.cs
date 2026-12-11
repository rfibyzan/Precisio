using FluentAssertions;
using Precisio.Core.Settings;

namespace Precisio.Core.Tests.Settings;

public class PluralTests
{
    [Theory]
    [InlineData(1, "{0} click")]
    [InlineData(0, "{0} clicks")]
    [InlineData(2, "{0} clicks")]
    [InlineData(-1, "{0} clicks")]
    [InlineData(1_000_001, "{0} clicks")]
    public void Only_exactly_one_takes_the_singular(long count, string expected)
    {
        Plural.Pick(count, "{0} click", "{0} clicks").Should().Be(expected);
    }
}
