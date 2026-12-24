using FluentAssertions;
using Precisio.Core.Windowing;

namespace Precisio.Core.Tests.Windowing;

public class SegmentTrackTests
{
    [Fact]
    public void Equal_widths_when_every_label_fits()
    {
        SegmentTrack.Ends([40, 60, 50], 300, 24).Should().Equal(100, 200, 300);
    }

    [Fact]
    public void A_label_that_just_fits_keeps_the_widths_equal()
    {
        SegmentTrack.Ends([40, 76], 200, 24).Should().Equal(100, 200);
        SegmentTrack.Ends([40, 77], 200, 24).Should().NotEqual([100, 200]);
    }

    [Fact]
    public void Equal_space_around_labels_when_one_does_not()
    {
        // 272 px for 100 + 40 + 36 leaves 96: 32 for each label.
        SegmentTrack.Ends([100, 40, 36], 272, 24).Should().Equal(132, 204, 272);
    }

    [Theory]
    [InlineData(272)]
    [InlineData(271)]
    [InlineData(100)]
    public void The_last_segment_ends_at_the_width(int width)
    {
        int[] ends = SegmentTrack.Ends([97, 41, 37], width, 24);

        ends.Should().HaveCount(3).And.BeInAscendingOrder();
        ends[^1].Should().Be(width);
    }

    [Fact]
    public void No_segments_have_no_ends()
    {
        SegmentTrack.Ends([], 200, 24).Should().BeEmpty();
    }
}
