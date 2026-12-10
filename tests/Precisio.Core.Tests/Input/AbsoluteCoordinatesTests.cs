using FluentAssertions;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Input;

public class AbsoluteCoordinatesTests
{
    // Windows maps a normalized coordinate back to a pixel as n * size / 65536 (rounded down).
    private static int ToPixel(int normalized, int origin, int size) =>
        origin + (int)((long)normalized * size / 65536);

    [Fact]
    public void Top_left_of_virtual_screen_maps_to_zero()
    {
        var screen = new VirtualScreen(-1920, 0, 3840, 1080);

        AbsoluteCoordinates.Normalize(new ScreenPoint(-1920, 0), screen)
            .Should().Be(new NormalizedPoint(0, 0));
    }

    [Theory]
    [InlineData(0, 1366)]
    [InlineData(0, 1920)]
    [InlineData(-1920, 3840)]
    [InlineData(0, 2560)]
    [InlineData(-2560, 7680)]
    public void Every_column_round_trips_to_the_same_pixel(int left, int width)
    {
        var screen = new VirtualScreen(left, 0, width, 1080);

        for (int x = left; x < left + width; x++)
        {
            var normalized = AbsoluteCoordinates.Normalize(new ScreenPoint(x, 0), screen);
            ToPixel(normalized.X, left, width).Should().Be(x);
        }
    }

    [Fact]
    public void Every_row_round_trips_on_a_screen_above_the_primary_monitor()
    {
        var screen = new VirtualScreen(0, -1440, 2560, 2520);

        for (int y = -1440; y < 1080; y++)
        {
            var normalized = AbsoluteCoordinates.Normalize(new ScreenPoint(0, y), screen);
            ToPixel(normalized.Y, -1440, 2520).Should().Be(y);
        }
    }

    [Fact]
    public void Points_outside_the_virtual_screen_are_clamped()
    {
        var screen = new VirtualScreen(0, 0, 1920, 1080);

        AbsoluteCoordinates.Normalize(new ScreenPoint(5000, -50), screen)
            .Should().Be(new NormalizedPoint(AbsoluteCoordinates.Max, 0));
    }
}
