using System.Diagnostics;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.Win32;

/// <summary>
/// A <c>WH_KEYBOARD_LL</c> hook that hands every key event to <c>onKey</c> and swallows it when that returns true.
/// </summary>
/// <remarks>
/// The hook runs on a <see cref="HookThread"/>: on the UI thread any stall would lose the emergency stop.
/// <c>onKey</c> runs on that thread and must return at once.
/// </remarks>
public sealed unsafe class KeyboardHook : IDisposable
{
    private readonly Func<KeyboardEvent, bool> _onKey;
    private readonly HookThread _thread;

    public KeyboardHook(Func<KeyboardEvent, bool> onKey)
    {
        _onKey = onKey;
        _thread = new HookThread(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, Callback, "Precisio keyboard hook");
    }

    public void Dispose() => _thread.Dispose();

    private LRESULT Callback(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code == PInvoke.HC_ACTION)
        {
            // Taken first: a recording's timing is when the key happened, not when it was looked at.
            long timestamp = Stopwatch.GetTimestamp();
            var info = (KBDLLHOOKSTRUCT*)lParam.Value;
            bool down = wParam.Value is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN;
            var e = new KeyboardEvent(
                new Key((ushort)info->vkCode), down, info->dwExtraInfo == InputTag.Value, info->time, timestamp);
            if (_onKey(e))
            {
                return new LRESULT(1);
            }
        }

        return PInvoke.CallNextHookEx(_thread.Hook, code, wParam, lParam);
    }
}

/// <summary>The key state Windows keeps for the whole desktop, physical and synthesized input alike.</summary>
public sealed class AsyncKeyState : IKeyState
{
    public bool IsDown(Key key) => (PInvoke.GetAsyncKeyState(key.VirtualKey) & 0x8000) != 0;
}
