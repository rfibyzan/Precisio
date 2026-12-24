using FluentAssertions;
using Precisio.Core.Clicking;
using Precisio.Core.Macros.Editing;
using Precisio.Core.Windowing;
using F = Precisio.Core.Windowing.PanelField;

namespace Precisio.Core.Tests.Windowing;

public class StepPanelLayoutTests
{
    private static IEnumerable<(IReadOnlyList<PanelCell> Cells, string Name)> EveryPanel()
    {
        foreach (var kind in Enum.GetValues<StepKind>())
        foreach (var click in Enum.GetValues<ClickAction>())
        foreach (var key in Enum.GetValues<KeyStepAction>())
        foreach (var hold in Enum.GetValues<HoldTargetKind>())
        foreach (var position in Enum.GetValues<PositionMode>())
        foreach (var repeat in Enum.GetValues<RepeatMode>())
        {
            var form = new StepForm
            {
                Kind = kind, ClickAction = click, KeyAction = key, Hold = hold, Position = position, Repeat = repeat,
            };
            yield return (StepPanelLayout.For(form), $"{kind} {click} {key} {hold} {position} {repeat}");
        }

        yield return (StepPanelLayout.Several, "several steps");
        yield return (StepPanelLayout.BlockEnd, "block end");
    }

    private static PanelField[] Fields(StepForm form) => [.. StepPanelLayout.For(form).Select(c => c.Field)];

    [Fact]
    public void Every_panel_fits_two_rows_inside_the_width()
    {
        foreach (var (cells, name) in EveryPanel())
        {
            cells.Should().NotBeEmpty(name);
            cells.Should().OnlyContain(c => c.Row >= 0 && c.Row <= 1, name);
            cells.Should().OnlyContain(c => c.Left >= 0 && c.Width > 0 && c.Left + c.Width <= StepPanelLayout.Width, name);
        }
    }

    [Fact]
    public void Fields_in_a_row_never_touch()
    {
        foreach (var (cells, name) in EveryPanel())
        foreach (var row in cells.GroupBy(c => c.Row))
        {
            PanelCell[] inRow = [.. row.OrderBy(c => c.Left)];
            for (int i = 1; i < inRow.Length; i++)
            {
                (inRow[i].Left - inRow[i - 1].Left - inRow[i - 1].Width).Should().BeGreaterThanOrEqualTo(8, name);
            }
        }
    }

    [Fact]
    public void Fields_come_in_reading_order()
    {
        foreach (var (cells, name) in EveryPanel())
        {
            cells.Select(c => (c.Row * 1000) + c.Left).Should().BeInAscendingOrder(name);
            cells.Select(c => (int)c.Field).Should().BeInAscendingOrder(name).And.OnlyHaveUniqueItems(name);
        }
    }

    [Fact]
    public void The_rows_fill_the_height()
    {
        (StepPanelLayout.FieldTop + StepPanelLayout.RowStep + StepPanelLayout.FieldHeight + 16)
            .Should().Be(StepPanelLayout.Height);
        (StepPanelLayout.FieldTop + StepPanelLayout.TextHeight + 16)
            .Should().Be(StepPanelLayout.Height, "the text field takes both rows");
    }

    [Fact]
    public void Choosing_a_timed_click_moves_nothing()
    {
        IReadOnlyList<PanelCell> single = StepPanelLayout.For(new StepForm { Kind = StepKind.Click });
        IReadOnlyList<PanelCell> timed = StepPanelLayout.For(new StepForm { Kind = StepKind.Click, ClickAction = ClickAction.Hold });

        timed.Should().Contain(single, "the button, the action and the position stay where they were");
        timed.Select(c => c.Field).Should().Equal(F.MouseButton, F.ClickAction, F.Duration, F.Unit, F.Position);
    }

    [Theory]
    [InlineData(StepKind.Click, HoldTargetKind.Keys)]
    [InlineData(StepKind.Scroll, HoldTargetKind.Keys)]
    [InlineData(StepKind.HoldWhile, HoldTargetKind.MouseButton)]
    public void Coordinates_show_only_for_a_fixed_position(StepKind kind, HoldTargetKind hold)
    {
        var form = new StepForm { Kind = kind, Hold = hold, Position = PositionMode.Cursor };

        Fields(form).Should().NotContain([F.X, F.Y, F.Pick]).And.Contain(F.Position);
        Fields(form with { Position = PositionMode.Fixed }).Should().ContainInOrder(F.Position, F.X, F.Y, F.Pick);
    }

    [Fact]
    public void A_move_always_shows_its_coordinates()
    {
        Fields(new StepForm { Kind = StepKind.Move, Position = PositionMode.Fixed }).Should().Equal(F.X, F.Y, F.Pick);
    }

    [Fact]
    public void Only_a_timed_action_shows_a_duration()
    {
        Fields(new StepForm { Kind = StepKind.Wait }).Should().Equal(F.Duration, F.Unit, F.DurationHelp);
        Fields(new StepForm { Kind = StepKind.Key }).Should().Equal(F.Keys, F.KeyAction, F.KeyHelp);
        Fields(new StepForm { Kind = StepKind.Key, KeyAction = KeyStepAction.Hold })
            .Should().Equal(F.Keys, F.KeyAction, F.Duration, F.Unit, F.DurationHelp);
    }

    [Theory]
    [InlineData(KeyStepAction.Down)]
    [InlineData(KeyStepAction.Up)]
    public void A_recorded_key_offers_its_four_actions_on_a_row_of_their_own(KeyStepAction action)
    {
        StepPanelLayout.For(new StepForm { Kind = StepKind.Key, KeyAction = action }).Should().Equal(
            new PanelCell(F.Keys, 0, 0, StepPanelLayout.Width),
            new PanelCell(F.KeyAction, 1, 0, StepPanelLayout.Width));
    }

    [Fact]
    public void Repeating_until_stopped_has_no_count()
    {
        Fields(new StepForm { Kind = StepKind.Repeat }).Should().Equal(F.RepeatMode, F.Rounds, F.Summary);
        Fields(new StepForm { Kind = StepKind.Repeat, Repeat = RepeatMode.UntilStopped })
            .Should().Equal(F.RepeatMode, F.Summary);
    }

    [Fact]
    public void Tahan_sambil_shows_what_it_holds()
    {
        Fields(new StepForm { Kind = StepKind.HoldWhile }).Should().Equal(F.HoldTarget, F.Keys, F.KeyHelp);
        Fields(new StepForm { Kind = StepKind.HoldWhile, Hold = HoldTargetKind.MouseButton })
            .Should().Equal(F.HoldTarget, F.MouseButton, F.Position);
    }
}
