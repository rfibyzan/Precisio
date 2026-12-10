using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

public class StepRowsTests
{
    // The design's macro: Wait / Ulangi 5 { F; Wait; Tahan W } / Tahan Shift sambil { Klik }.
    private static readonly StepList Design = StepList.Of(
        Wait(1000),
        Repeat(5, Press(Keys.F), Wait(200), HoldFor(KeyChord.Of(Keys.W), 2000)),
        HoldWhile(Keys.Shift, Click(MouseButton.Left, 1, At(412, 318))));

    [Fact]
    public void Rows_list_blocks_their_steps_and_end_rows()
    {
        IReadOnlyList<StepRow> rows = StepRows.Build(Design);

        rows.Select(r => r.Path.ToString()).Should().Equal("0", "1", "1.0", "1.1", "1.2", "1", "2", "2.0", "2");
        rows.Select(r => r.Number).Should().Equal(1, 2, 3, 4, 5, 2, 6, 7, 6);
        rows.Select(r => r.Depth).Should().Equal(0, 0, 1, 1, 1, 0, 0, 1, 0);
        rows.Select(r => r.IsBlockEnd).Should().Equal(false, false, false, false, false, true, false, false, true);
    }

    [Fact]
    public void Rows_carry_their_step_and_end_rows_their_block()
    {
        IReadOnlyList<StepRow> rows = StepRows.Build(Design);

        rows[3].Step.Should().Be(Wait(200));
        rows[5].Step.Should().BeSameAs(Design[1]);
        rows[8].Step.Should().BeSameAs(Design[2]);
    }

    [Fact]
    public void Row_numbers_match_DisplayNumber()
    {
        StepList steps = StepList.Of(
            Wait(1),
            Repeat(2, Wait(1), HoldWhile(Keys.Shift, Press(Keys.A), Repeat(3, Wait(2))), Wait(3)),
            Repeat(2),
            Press(Keys.B));

        foreach (StepRow row in StepRows.Build(steps).Where(r => !r.IsBlockEnd))
        {
            row.Number.Should().Be(MacroSummary.DisplayNumber(steps, row.Path), $"row {row.Path}");
        }
    }

    [Fact]
    public void Empty_macro_has_no_rows()
    {
        StepRows.Build(StepList.Empty).Should().BeEmpty();
    }

    [Fact]
    public void Ten_thousand_steps_give_ten_thousand_rows()
    {
        StepList steps = new(Enumerable.Range(0, 10_000).Select(i => (MacroStep)Wait(i)));

        IReadOnlyList<StepRow> rows = StepRows.Build(steps);

        rows.Should().HaveCount(10_000);
        rows[^1].Number.Should().Be(10_000);
    }
}
