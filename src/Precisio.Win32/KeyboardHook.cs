using System.ComponentModel;
using System.Runtime.InteropServices;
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
/// The hook lives on a thread of its own that does nothing but pump its messages, so it keeps answering while the
/// UI thread is busy. Windows passes a key on, and may remove the hook, when the hook does not answer in time; on
/// the UI thread any stall there would lose the emergency stop. <c>onKey</c> runs on that thread and must return
/// at once.
/// </remarks>
public sealed unsafe class KeyboardHook : IDisposable
{
    private readonly Func<KeyboardEvent, bool> _onKey;

    /// <summary>Kept in a field so the garbage collector does not free it while Windows still calls it.</summary>
    private readonly HOOKPROC _callback;

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _started = new();
    private UnhookWindowsHookExSafeHandle? _hook;
    private uint _threadId;
    private int _startError;

    public KeyboardHook(Func<KeyboardEvent, bool> onKey)
    {
        _onKey = onKey;
        _callback = Callback;
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "Precisio keyboard hook",
            Priority = ThreadPriority.Highest,
        };
        _thread.Start();
        _started.Wait();
        _started.Dispose();
        if (_startError != 0)
        {
            throw new Win32Exception(_startError);
        }
    }

    public void Dispose()
    {
        if (_thread.IsAlive)
        {
            PInvoke.PostThreadMessage(_threadId, PInvoke.WM_QUIT, 0, 0);
            _thread.Join();
        }
    }

    private void Run()
    {
        _threadId = PInvoke.GetCurrentThreadId();

        // Gives the thread its message queue now, so Dispose can always post WM_QUIT to it.
        PInvoke.PeekMessage(out _, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);

        _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _callback, PInvoke.GetModuleHandle((string?)null), 0);
        if (_hook.IsInvalid)
        {
            _startError = Marshal.GetLastPInvokeError();
            _started.Set();
            return;
        }

        _started.Set();

        // Windows calls the hook from inside GetMessage; there is nothing to dispatch.
        while (PInvoke.GetMessage(out _, default, 0, 0) > 0)
        {
        }

        _hook.Dispose();
    }

    private LRESULT Callback(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code == PInvoke.HC_ACTION)
        {
            var info = (KBDLLHOOKSTRUCT*)lParam.Value;
            bool down = wParam.Value is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN;
            var e = new KeyboardEvent(
                new Key((ushort)info->vkCode), down, info->dwExtraInfo == InputTag.Value, info->time);
            if (_onKey(e))
            {
                return new LRESULT(1);
            }
        }

        return PInvoke.CallNextHookEx(_hook, code, wParam, lParam);
    }
}

/// <summary>The key state Windows keeps for the whole desktop, physical and synthesized input alike.</summary>
public sealed class AsyncKeyState : IKeyState
{
    public bool IsDown(Key key) => (PInvoke.GetAsyncKeyState(key.VirtualKey) & 0x8000) != 0;
}
