using FluentAssertions;
using Precisio.Core.Windowing;

namespace Precisio.Core.Tests.Windowing;

public class TitleBarHitTestTests
{
    private const int Width = 760;
    private const int Bar = 40;
    private const int Border = 8;

    private static WindowArea Classify(int x, int y, bool resizable = true, bool maximized = false) =>
        TitleBarHitTest.Classify(x, y, Width, Bar, Border, resizable, maximized);

    [Fact]
    public void Point_in_title_bar_is_caption() =>
        Classify(300, 20).Should().Be(WindowArea.Caption);

    [Fact]
    public void Point_below_title_bar_is_client()
    {
        Classify(300, 40).Should().Be(WindowArea.Client);
        Classify(300, 39).Should().Be(WindowArea.Caption);
    }

    [Fact]
    public void Top_band_of_resizable_window_is_top_edge()
    {
        Classify(300, 0).Should().Be(WindowArea.Top);
        Classify(300, 7).Should().Be(WindowArea.Top);
        Classify(300, 8).Should().Be(WindowArea.Caption);
    }

    [Fact]
    public void Top_corners_are_twice_the_border_wide()
    {
        Classify(0, 0).Should().Be(WindowArea.TopLeft);
        Classify(15, 3).Should().Be(WindowArea.TopLeft);
        Classify(16, 3).Should().Be(WindowArea.Top);
        Classify(759, 0).Should().Be(WindowArea.TopRight);
        Classify(744, 3).Should().Be(WindowArea.TopRight);
        Classify(743, 3).Should().Be(WindowArea.Top);
    }

    [Fact]
    public void Fixed_size_window_has_no_top_edge()
    {
        Classify(300, 0, resizable: false).Should().Be(WindowArea.Caption);
        Classify(0, 0, resizable: false).Should().Be(WindowArea.Caption);
    }

    [Fact]
    public void Maximized_window_has_no_top_edge() =>
        Classify(300, 0, resizable: true, maximized: true).Should().Be(WindowArea.Caption);

    [Fact]
    public void Scaled_values_are_used_as_given()
    {
        TitleBarHitTest.Classify(570, 59, 1140, 60, 12, resizable: true, maximized: false).Should().Be(WindowArea.Caption);
        TitleBarHitTest.Classify(570, 11, 1140, 60, 12, resizable: true, maximized: false).Should().Be(WindowArea.Top);
    }
}
