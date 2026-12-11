using FluentAssertions;
using Precisio.Core.Clicking;
using Precisio.Core.Macros.Editing;
using Precisio.Core.Windowing;
using static Precisio.Core.Windowing.InspectorRow;

namespace Precisio.Core.Tests.Windowing;

public class InspectorLayoutTests
{
    private static IEnumerable<(IReadOnlyList<InspectorRow> Rows, string Name)> EveryPanel()
    {
        foreach (var kind in Enum.GetValues<StepKind>())
        foreach (var hold in Enum.GetValues<HoldTargetKind>())
        foreach (var position in Enum.GetValues<PositionMode>())
        foreach (var repeat in Enum.GetValues<RepeatMode>())
        foreach (var error in new[] { false, true })
        foreach (var blockEnd in new[] { false, true })
        {
            yield return (InspectorLayout.Rows(kind, hold, position, repeat, error, blockEnd),
                $"{kind} {hold} {position} {repeat} error={error} end={blockEnd}");
        }
    }

    [Fact]
    public void Every_panel_fits()
    {
        foreach (var (rows, name) in EveryPanel())
        {
            InspectorLayout.TotalHeight(rows).Should().BeLessThanOrEqualTo(InspectorLayout.Available, name);
        }
    }

    [Fact]
    public void TotalHeight_adds_gaps_between_rows()
    {
        InspectorLayout.TotalHeight([Header, Separator, Actions]).Should().Be(42 + 1 + 36 + (2 * 16));
    }

    [Fact]
    public void Hold_for_a_mouse_button_at_a_fixed_point_with_an_error_is_the_tallest()
    {
        var rows = InspectorLayout.Rows(StepKind.HoldFor, HoldTargetKind.MouseButton, PositionMode.Fixed, RepeatMode.Count, true, false);
        var withoutError = InspectorLayout.Rows(StepKind.HoldFor, HoldTargetKind.MouseButton, PositionMode.Fixed, RepeatMode.Count, false, false);

        rows.Should().Equal(Header, Choice, Choice, Choice, Coordinates, Number, Error, Separator, Actions);
        InspectorLayout.TotalHeight(rows).Should().Be(481).And.Be(InspectorLayout.Available);
        EveryPanel().Max(p => InspectorLayout.TotalHeight(p.Rows)).Should().Be(481);
        InspectorLayout.TotalHeight(withoutError).Should().Be(445);
    }

    [Fact]
    public void Click_at_a_fixed_point_shows_coordinates()
    {
        InspectorLayout.Rows(StepKind.Click, HoldTargetKind.Keys, PositionMode.Fixed, RepeatMode.Count, false, false)
            .Should().Equal(Header, Pair, Choice, Coordinates, Separator, Actions);
    }

    [Fact]
    public void Repeat_until_stopped_hides_the_count()
    {
        InspectorLayout.Rows(StepKind.Repeat, HoldTargetKind.Keys, PositionMode.Cursor, RepeatMode.UntilStopped, false, false)
            .Should().Equal(Header, Choice, Summary, Separator, Actions);
    }

    [Fact]
    public void A_block_end_has_only_its_actions()
    {
        InspectorLayout.Rows(StepKind.Repeat, HoldTargetKind.Keys, PositionMode.Cursor, RepeatMode.Count, true, true)
            .Should().Equal(Header, Separator, Actions);
    }

    [Fact]
    public void Several_selected_steps_show_a_summary_and_the_actions()
    {
        InspectorLayout.SelectionRows().Should().Equal(
            InspectorRow.Header, InspectorRow.Summary, InspectorRow.Separator, InspectorRow.Actions);
        InspectorLayout.TotalHeight(InspectorLayout.SelectionRows()).Should().BeLessThanOrEqualTo(InspectorLayout.Available);
    }
}
