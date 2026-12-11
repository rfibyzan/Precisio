using System.Diagnostics;
using Precisio.Core.Input;
using Precisio.Core.Recording;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.Win32;

/// <summary>
/// A <c>WH_MOUSE_LL</c> hook that hands every mouse event to <c>onEvent</c> as it was, for recording. It never
/// swallows input. Installed only while recording, so it costs nothing otherwise.
/// </summary>
/// <remarks><c>onEvent</c> runs on the hook's own thread and must return at once: copy the event and go.</remarks>
public sealed unsafe class MouseHook : IDisposable
{
    private readonly Action<RecordedEvent> _onEvent;
    private readonly HookThread _thread;

    public MouseHook(Action<RecordedEvent> onEvent)
    {
        _onEvent = onEvent;
        _thread = new HookThread(WINDOWS_HOOK_ID.WH_MOUSE_LL, Callback, "Precisio mouse hook");
    }

    public void Dispose() => _thread.Dispose();

    private LRESULT Callback(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code == PInvoke.HC_ACTION)
        {
            long timestamp = Stopwatch.GetTimestamp();
            var info = (MSLLHOOKSTRUCT*)lParam.Value;

            // Per-monitor aware screen coordinates: physical pixels, as Precisio is PerMonitorV2.
            var at = new ScreenPoint(info->pt.X, info->pt.Y);
            short high = (short)(info->mouseData >> 16);
            MouseButton side = (uint)(ushort)high == PInvoke.XBUTTON2 ? MouseButton.X2 : MouseButton.X1;
            RecordedEvent? e = (uint)wParam.Value switch
            {
                PInvoke.WM_MOUSEMOVE => RecordedEvent.Move(timestamp, at),
                PInvoke.WM_LBUTTONDOWN => RecordedEvent.Button(timestamp, MouseButton.Left, true, at),
                PInvoke.WM_LBUTTONUP => RecordedEvent.Button(timestamp, MouseButton.Left, false, at),
                PInvoke.WM_RBUTTONDOWN => RecordedEvent.Button(timestamp, MouseButton.Right, true, at),
                PInvoke.WM_RBUTTONUP => RecordedEvent.Button(timestamp, MouseButton.Right, false, at),
                PInvoke.WM_MBUTTONDOWN => RecordedEvent.Button(timestamp, MouseButton.Middle, true, at),
                PInvoke.WM_MBUTTONUP => RecordedEvent.Button(timestamp, MouseButton.Middle, false, at),
                PInvoke.WM_XBUTTONDOWN => RecordedEvent.Button(timestamp, side, true, at),
                PInvoke.WM_XBUTTONUP => RecordedEvent.Button(timestamp, side, false, at),
                PInvoke.WM_MOUSEWHEEL => RecordedEvent.Wheel(timestamp, false, high, at),
                PInvoke.WM_MOUSEHWHEEL => RecordedEvent.Wheel(timestamp, true, high, at),
                _ => null,
            };

            if (e is { } recorded)
            {
                _onEvent(recorded with { IsFromPrecisio = info->dwExtraInfo == InputTag.Value });
            }
        }

        return PInvoke.CallNextHookEx(_thread.Hook, code, wParam, lParam);
    }
}
