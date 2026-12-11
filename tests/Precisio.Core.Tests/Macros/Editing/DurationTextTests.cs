using FluentAssertions;
using Precisio.Core.Macros.Editing;

namespace Precisio.Core.Tests.Macros.Editing;

public class DurationTextTests
{
    private const char Comma = ',';

    public static TheoryData<long, string, DurationUnit> FormatCases => new()
    {
        { 0, "0", DurationUnit.Milliseconds },
        { 1_000, "1", DurationUnit.Milliseconds },
        { 200_000, "200", DurationUnit.Milliseconds },
        { 1_500_000, "1500", DurationUnit.Milliseconds },
        { 2_000_000, "2", DurationUnit.Seconds },
        { 90_000_000, "90", DurationUnit.Seconds },
        { 120_000_000, "2", DurationUnit.Minutes },
        { 16_700, "16,7", DurationUnit.Milliseconds },
        { 16_732, "16,732", DurationUnit.Milliseconds },
        { 1, "0,001", DurationUnit.Milliseconds },
        { 86_400_000_000, "1440", DurationUnit.Minutes },
    };

    [Theory]
    [MemberData(nameof(FormatCases))]
    public void Format_uses_the_largest_whole_unit(long microseconds, string number, DurationUnit unit)
    {
        DurationText.Format(microseconds, Comma).Should().Be((number, unit));
    }

    [Fact]
    public void Format_never_groups_thousands()
    {
        DurationText.Format(1_500_000, Comma).Number.Should().NotContain(".");
    }

    [Theory]
    [InlineData("2", DurationUnit.Seconds, 2_000_000)]
    [InlineData("1,5", DurationUnit.Seconds, 1_500_000)]
    [InlineData("16,7", DurationUnit.Milliseconds, 16_700)]
    [InlineData(" 3 ", DurationUnit.Minutes, 180_000_000)]
    [InlineData("0,0005", DurationUnit.Milliseconds, 1)]
    [InlineData("0", DurationUnit.Milliseconds, 0)]
    public void TryParse_reads_the_number_in_the_unit(string text, DurationUnit unit, long expected)
    {
        DurationText.TryParse(text, unit, Comma, out var microseconds).Should().Be(DurationParseError.None);
        microseconds.Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(FormatCases))]
    public void TryParse_round_trips_every_format(long microseconds, string number, DurationUnit unit)
    {
        var formatted = DurationText.Format(microseconds, Comma);
        formatted.Should().Be((number, unit));
        DurationText.TryParse(formatted.Number, formatted.Unit, Comma, out var parsed).Should().Be(DurationParseError.None);
        parsed.Should().Be(microseconds);
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("1.500")]
    public void TryParse_rejects_a_dot(string text)
    {
        DurationText.TryParse(text, DurationUnit.Seconds, Comma, out _).Should().Be(DurationParseError.WrongDecimalSeparator);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData("-5")]
    [InlineData("abc")]
    [InlineData("1,2,3")]
    public void TryParse_rejects_what_is_not_a_number(string text)
    {
        DurationText.TryParse(text, DurationUnit.Seconds, Comma, out _).Should().Be(DurationParseError.NotANumber);
    }

    [Fact]
    public void TryParse_rejects_a_giant_number()
    {
        DurationText.TryParse("99999999999999999999", DurationUnit.Minutes, Comma, out _).Should().Be(DurationParseError.TooLarge);
    }

    [Fact]
    public void TryParse_leaves_the_range_to_the_form()
    {
        DurationText.TryParse("1441", DurationUnit.Minutes, Comma, out var microseconds).Should().Be(DurationParseError.None);
        microseconds.Should().Be(86_460_000_000);
    }
}
