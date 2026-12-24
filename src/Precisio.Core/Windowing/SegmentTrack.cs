namespace Precisio.Core.Windowing;

/// <summary>How wide each segment of a segmented control is.</summary>
public static class SegmentTrack
{
    /// <summary>
    /// The right edge of every segment, the last at <paramref name="width"/>. All segments are equally wide unless
    /// one label would not fit; then each label gets the same space around it.
    /// </summary>
    /// <param name="labels">The width of each label.</param>
    /// <param name="space">The least room a label needs around it, left and right together.</param>
    public static int[] Ends(IReadOnlyList<int> labels, int width, int space)
    {
        int count = labels.Count;
        var ends = new int[count];
        int widest = 0;
        int total = 0;
        for (int i = 0; i < count; i++)
        {
            widest = Math.Max(widest, labels[i]);
            total += labels[i];
        }

        bool equal = (widest + space) * count <= width;
        int before = 0;
        for (int i = 0; i < count; i++)
        {
            before += labels[i];
            ends[i] = equal ? width * (i + 1) / count : before + ((width - total) * (i + 1) / count);
        }

        return ends;
    }
}
