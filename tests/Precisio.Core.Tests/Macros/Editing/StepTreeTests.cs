using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

public class StepTreeTests
{
    private static readonly StepList Sample = StepList.Of(Wait(1), Repeat(2, Press(Keys.F), Wait(2)));

    [Fact]
    public void Get_reads_nested_steps()
    {
        StepTree.Get(Sample, Path(1, 1)).Should().Be(Wait(2));
        StepTree.Get(Sample, Path(0)).Should().Be(Wait(1));
    }

    [Fact]
    public void Insert_at_the_end_index_appends()
    {
        StepList result = StepTree.Insert(Sample, Path(2), Wait(3));

        result.Should().Equal(Wait(1), Repeat(2, Press(Keys.F), Wait(2)), Wait(3));
    }

    [Fact]
    public void Insert_into_a_nested_list()
    {
        StepList result = StepTree.Insert(Sample, Path(1, 1), Wait(5));

        result.Should().Equal(Wait(1), Repeat(2, Press(Keys.F), Wait(5), Wait(2)));
    }

    [Fact]
    public void Insert_into_an_empty_block()
    {
        StepList result = StepTree.Insert(StepList.Of(Repeat(2)), Path(0, 0), Wait(1));

        result.Should().Equal(Repeat(2, Wait(1)));
    }

    [Fact]
    public void Remove_takes_out_a_nested_step()
    {
        StepTree.Remove(Sample, Path(1, 0)).Should().Equal(Wait(1), Repeat(2, Wait(2)));
    }

    [Fact]
    public void Remove_of_a_block_takes_its_steps()
    {
        StepTree.Remove(Sample, Path(1)).Should().Equal(Wait(1));
    }

    public static TheoryData<Action> BadPaths => new()
    {
        () => StepTree.Get(Sample, Path()),
        () => StepTree.Get(Sample, Path(2)),
        () => StepTree.Get(Sample, Path(-1)),
        () => StepTree.Get(Sample, Path(0, 0)),
        () => StepTree.Insert(Sample, Path(3), Wait(1)),
        () => StepTree.Insert(Sample, Path(), Wait(1)),
        () => StepTree.Insert(Sample, Path(0, 0), Wait(1)),
        () => StepTree.Remove(Sample, Path(2)),
        () => StepTree.Remove(Sample, Path(1, 2)),
        () => StepTree.RemoveRange(Sample, Path(1), 2),
        () => StepTree.InsertRange(Sample, Path(3), [Wait(1)]),
    };

    [Theory]
    [MemberData(nameof(BadPaths))]
    public void Bad_paths_throw_ArgumentException(Action call)
    {
        call.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Height_counts_block_levels()
    {
        StepTree.Height(Wait(1)).Should().Be(0);
        StepTree.Height(Repeat(2)).Should().Be(1);
        StepTree.Height(Repeat(2, HoldWhile(Keys.Shift, Wait(1)))).Should().Be(2);
        StepTree.Height(Repeat(2, Wait(1), HoldWhile(Keys.Shift, Repeat(3)), Wait(1))).Should().Be(3);
    }

    [Fact]
    public void Fits_follows_MaxDepth()
    {
        RepeatStep twoLevels = Repeat(2, Repeat(3));

        StepTree.Fits(Repeat(2), 8).Should().BeTrue();
        StepTree.Fits(Repeat(2), 9).Should().BeFalse();
        StepTree.Fits(twoLevels, 7).Should().BeTrue();
        StepTree.Fits(twoLevels, 8).Should().BeFalse();
        StepTree.Fits(Wait(1), 9).Should().BeTrue();
    }

    [Fact]
    public void InsertRange_puts_the_steps_in_order_at_the_path()
    {
        StepTree.InsertRange(StepList.Of(Wait(1), Wait(4)), Path(1), [Wait(2), Wait(3)])
            .Should().Equal(Wait(1), Wait(2), Wait(3), Wait(4));
    }

    [Fact]
    public void InsertRange_reaches_into_blocks()
    {
        StepTree.InsertRange(StepList.Of(Repeat(2, Wait(1))), Path(0, 1), [Wait(2), Wait(3)])
            .Should().Equal(Repeat(2, Wait(1), Wait(2), Wait(3)));
    }

    [Fact]
    public void RemoveRange_takes_out_consecutive_steps()
    {
        StepTree.RemoveRange(StepList.Of(Wait(1), Wait(2), Wait(3), Wait(4)), Path(1), 2)
            .Should().Equal(Wait(1), Wait(4));
    }
}