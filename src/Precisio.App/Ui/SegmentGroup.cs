using Precisio.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Precisio.App.Ui;

/// <summary>
/// The segments of one track, side by side. The pill behind the chosen one slides to the next choice; every segment
/// paints the part of it that is over itself.
/// </summary>
internal sealed unsafe class SegmentGroup
{
    private const long SlideUs = 250_000;

    private readonly OwnerButton[] _segments;

    /// <summary>Where the pill is, in segments: 1.5 is halfway between the second and the third.</summary>
    private Tween _position = Tween.At(0);

    /// <summary><see cref="_position"/> in this frame, the same for every segment that paints it.</summary>
    private double _shown;

    public SegmentGroup(params OwnerButton[] segments)
    {
        _segments = segments;
        foreach (OwnerButton segment in segments)
        {
            segment.Group = this;
        }
    }

    public void Choose(OwnerButton segment)
    {
        int index = Array.IndexOf(_segments, segment);
        long now = ButtonMotion.NowUs;
        if (ButtonMotion.Animates(segment))
        {
            _position = _position.To(index, now, SlideUs);
            ButtonMotion.StartGroupTimer(_segments[0].Hwnd);
        }
        else
        {
            _position = Tween.At(index);
        }

        Show(now);
    }

    public void OnFrame()
    {
        long now = ButtonMotion.NowUs;
        if (!_position.IsMovingAt(now))
        {
            ButtonMotion.StopGroupTimer(_segments[0].Hwnd);
        }

        Show(now);
    }

    /// <summary>The pill in <paramref name="segment"/>'s own coordinates; false when nothing is chosen.</summary>
    public bool TryGetPill(OwnerButton segment, out RECT pill)
    {
        pill = default;
        if (!Array.Exists(_segments, s => s.Checked))
        {
            return false;
        }

        // Read from the windows each time, so a new layout or DPI needs no word here.
        int before = (int)_shown;
        double part = _shown - before;
        PInvoke.GetWindowRect(_segments[before].Hwnd, out RECT from);
        PInvoke.GetWindowRect(_segments[Math.Min(before + 1, _segments.Length - 1)].Hwnd, out RECT to);
        PInvoke.GetWindowRect(segment.Hwnd, out RECT own);
        pill.left = (int)Math.Round(from.left + (to.left - from.left) * part) - own.left;
        pill.right = (int)Math.Round(from.right + (to.right - from.right) * part) - own.left;
        pill.bottom = own.bottom - own.top;
        return true;
    }

    private void Show(long nowUs)
    {
        _shown = _position.ValueAt(nowUs);
        foreach (OwnerButton segment in _segments)
        {
            PInvoke.InvalidateRect(segment.Hwnd, (RECT*)null, false);
        }
    }
}
