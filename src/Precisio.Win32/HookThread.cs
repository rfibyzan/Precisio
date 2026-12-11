using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.Win32;

/// <summary>
/// A low-level hook on a thread of its own that does nothing but pump its messages, so it keeps answering while
/// the UI thread is busy.
/// </summary>
/// <remarks>
/// Windows passes input on, and may remove the hook, when the hook does not answer in time. The callback runs on
/// this thread and must return at once.
/// </remarks>
internal sealed class HookThread : IDisposable
{
    /// <summary>Kept in a field so the garbage collector does not free it while Windows still calls it.</summary>
    private readonly HOOKPROC _callback;
    private readonly WINDOWS_HOOK_ID _id;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _started = new();
    private uint _threadId;
    private int _startError;

    /// <exception cref="Win32Exception">Windows refused the hook.</exception>
    public HookThread(WINDOWS_HOOK_ID id, HOOKPROC callback, string name)
    {
        _id = id;
        _callback = callback;
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = name,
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

    /// <summary>The hook, for <c>CallNextHookEx</c>. Set before Windows first calls the callback, on its thread.</summary>
    public UnhookWindowsHookExSafeHandle? Hook { get; private set; }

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

        using UnhookWindowsHookExSafeHandle hook = PInvoke.SetWindowsHookEx(_id, _callback, PInvoke.GetModuleHandle((string?)null), 0);
        Hook = hook;
        if (hook.IsInvalid)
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
    }
}
