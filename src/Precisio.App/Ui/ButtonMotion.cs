using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Precisio.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>
/// What moves on an <see cref="OwnerButton"/>: the hover colour and the check mark. A timer runs only while something
/// is moving, and with "Animation effects" off in Windows every change is there at once.
/// </summary>
internal sealed unsafe class ButtonMotion
{
    private const long HoverUs = 150_000;
    private const long CheckUs = 350_000;
    private const long QuickCheckUs = 150_000;
    private const uint FrameMs = 10;
    private const nuint SubclassId = 2;
    private const nuint ButtonTimer = 1;
    private const nuint GroupTimer = 2;

    private static readonly Dictionary<HWND, ButtonMotion> s_motions = [];

    private readonly OwnerButton _button;
    private bool _hot;
    private Tween _hover = Tween.At(0);
    private Tween _check = Tween.At(0);

    public ButtonMotion(OwnerButton button)
    {
        _button = button;
        s_motions[button.Hwnd] = this;
        PInvoke.SetWindowSubclass(button.Hwnd, &Procedure, SubclassId, 0);
    }

    /// <summary>0 with the pointer elsewhere, 1 with it on the button.</summary>
    public double Hover => _hover.ValueAt(NowUs);

    /// <summary>0 unchecked, 1 checked.</summary>
    public double Check => _check.ValueAt(NowUs);

    public static long NowUs => (long)Stopwatch.GetElapsedTime(0).TotalMicroseconds;

    /// <summary>
    /// Whether a new choice on <paramref name="button"/> may move: the user made it there, and Windows shows
    /// animations. A value that comes from a file, a step or "Kembalikan default" is just there.
    /// </summary>
    public static bool Animates(OwnerButton button) => PInvoke.GetFocus() == button.Hwnd && AnimationsEnabled;

    public void SetChecked(bool isChecked)
    {
        // A check mark is drawn; a radio's dot and taking either away are over sooner.
        long duration = isChecked && _button.Kind == ButtonKind.Checkbox ? CheckUs : QuickCheckUs;
        _check = Animates(_button) || (!isChecked && AnimationsEnabled && PInvoke.IsWindowVisible(_button.Hwnd))
            ? _check.To(isChecked ? 1 : 0, NowUs, duration)
            : Tween.At(isChecked ? 1 : 0);
        StartTimer();
    }

    /// <summary>Calls <see cref="SegmentGroup.OnFrame"/> until <see cref="StopGroupTimer"/>.</summary>
    public static void StartGroupTimer(HWND button) => PInvoke.SetTimer(button, GroupTimer, FrameMs, null);

    public static void StopGroupTimer(HWND button) => PInvoke.KillTimer(button, GroupTimer);

    private static bool AnimationsEnabled
    {
        get
        {
            BOOL enabled = true;
            PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION, 0, &enabled, 0);
            return enabled;
        }
    }

    private void SetHot(bool hot)
    {
        if (hot == _hot)
        {
            return;
        }

        _hot = hot;
        _hover = AnimationsEnabled ? _hover.To(hot ? 1 : 0, NowUs, HoverUs) : Tween.At(hot ? 1 : 0);
        StartTimer();
        if (hot)
        {
            var track = new TRACKMOUSEEVENT
            {
                cbSize = (uint)sizeof(TRACKMOUSEEVENT),
                dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
                hwndTrack = _button.Hwnd,
            };
            PInvoke.TrackMouseEvent(&track);
        }
    }

    private void StartTimer()
    {
        PInvoke.InvalidateRect(_button.Hwnd, (RECT*)null, false);
        long now = NowUs;
        if (_hover.IsMovingAt(now) || _check.IsMovingAt(now))
        {
            PInvoke.SetTimer(_button.Hwnd, ButtonTimer, FrameMs, null);
        }
    }

    private void OnFrame()
    {
        long now = NowUs;
        if (!_hover.IsMovingAt(now) && !_check.IsMovingAt(now))
        {
            PInvoke.KillTimer(_button.Hwnd, ButtonTimer);
        }

        PInvoke.InvalidateRect(_button.Hwnd, (RECT*)null, false);
    }

    private void OnMouseMove(LPARAM position)
    {
        // Touch and pen leave the cursor where they tapped; a hover colour would stay there.
        bool isTouch = ((nuint)PInvoke.GetMessageExtraInfo().Value & 0xFFFFFF00) == 0xFF515700;

        // While the button is held down it hears about the pointer outside it too.
        int x = (short)(position.Value & 0xFFFF);
        int y = (short)((position.Value >> 16) & 0xFFFF);
        PInvoke.GetClientRect(_button.Hwnd, out RECT client);
        SetHot(!isTouch && x >= 0 && y >= 0 && x < client.right && y < client.bottom);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT Procedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        if (s_motions.TryGetValue(hwnd, out ButtonMotion? motion))
        {
            switch (message)
            {
                case PInvoke.WM_MOUSEMOVE:
                    motion.OnMouseMove(lParam);
                    break;
                case PInvoke.WM_MOUSELEAVE:
                case PInvoke.WM_ENABLE when wParam.Value == 0:
                    motion.SetHot(false);
                    break;
                case PInvoke.WM_TIMER when wParam.Value == ButtonTimer:
                    motion.OnFrame();
                    return default;
                case PInvoke.WM_TIMER when wParam.Value == GroupTimer:
                    motion._button.Group?.OnFrame();
                    return default;
                case PInvoke.WM_NCDESTROY:
                    PInvoke.RemoveWindowSubclass(hwnd, &Procedure, id);
                    s_motions.Remove(hwnd);
                    break;
            }
        }

        return PInvoke.DefSubclassProc(hwnd, message, wParam, lParam);
    }
}
