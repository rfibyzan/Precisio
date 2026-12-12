using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>A top-level Win32 window whose messages go to <see cref="OnMessage"/>.</summary>
internal abstract unsafe class Window
{
    // Windows live on the UI thread only, so a plain dictionary is enough.
    private static readonly Dictionary<nint, Window> s_windows = [];
    private static Window? s_creating;

    public HWND Handle { get; private set; }

    /// <summary>Set when a message handler throws; the message loop reports it and exits.</summary>
    public static Exception? UnhandledException { get; private set; }

    protected static void RegisterClass(string name, HCURSOR cursor, WNDCLASS_STYLES style = 0)
    {
        fixed (char* className = name)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                style = style,
                lpfnWndProc = &WindowProcedure,
                hInstance = Instance,
                hCursor = cursor,
                hIcon = AppIcon(SYSTEM_METRICS_INDEX.SM_CXICON),
                hIconSm = AppIcon(SYSTEM_METRICS_INDEX.SM_CXSMICON),
                lpszClassName = className,
            };

            if (PInvoke.RegisterClassEx(&windowClass) == 0)
            {
                throw new Win32Exception();
            }
        }
    }

    /// <summary>
    /// Precisio's icon (<c>ApplicationIcon</c>, which the compiler stores as icon resource 32512) at the size of
    /// <paramref name="metric"/>. Shared: Windows keeps one copy and frees it with the process.
    /// </summary>
    private static HICON AppIcon(SYSTEM_METRICS_INDEX metric)
    {
        int size = PInvoke.GetSystemMetrics(metric);
        return (HICON)(nint)PInvoke.LoadImage(Instance, (PCWSTR)(char*)32512, GDI_IMAGE_TYPE.IMAGE_ICON, size, size,
            IMAGE_FLAGS.LR_SHARED).Value;
    }

    protected static HINSTANCE Instance => (HINSTANCE)(nint)PInvoke.GetModuleHandle((PCWSTR)null).Value;

    protected static HCURSOR ArrowCursor => PInvoke.LoadCursor(default, PInvoke.IDC_ARROW);

    protected void Create(string className, string title, WINDOW_STYLE style, WINDOW_EX_STYLE exStyle,
        int x, int y, int width, int height, HWND owner = default, int id = 0)
    {
        s_creating = this;
        try
        {
            HWND hwnd;
            fixed (char* classChars = className)
            fixed (char* titleChars = title)
            {
                hwnd = PInvoke.CreateWindowEx(exStyle, classChars, titleChars, style, x, y, width, height,
                    owner, (HMENU)(nint)id, Instance, null);
            }

            if (hwnd.IsNull)
            {
                throw UnhandledException ?? new Win32Exception();
            }
        }
        finally
        {
            s_creating = null;
        }
    }

    /// <summary>Creates a control of a system class (BUTTON, EDIT) inside <paramref name="parent"/>.</summary>
    protected static HWND CreateChild(string className, string text, WINDOW_STYLE style, HWND parent, int id)
    {
        fixed (char* classChars = className)
        fixed (char* textChars = text)
        {
            HWND hwnd = PInvoke.CreateWindowEx(default, classChars, textChars, style | WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE,
                0, 0, 0, 0, parent, (HMENU)(nint)id, Instance, null);
            return hwnd.IsNull ? throw new Win32Exception() : hwnd;
        }
    }

    protected virtual LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam) =>
        PInvoke.DefWindowProc(Handle, message, wParam, lParam);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (!s_windows.TryGetValue(hwnd, out Window? window))
        {
            if (s_creating is null)
            {
                return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
            }

            window = s_creating;
            window.Handle = hwnd;
            s_windows[hwnd] = window;
        }

        try
        {
            return window.OnMessage(message, wParam, lParam);
        }
        catch (Exception exception)
        {
            // An exception must not unwind into user32. Remember it, end the loop, and report it there.
            UnhandledException ??= exception;
            PInvoke.PostQuitMessage(1);
            return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
        }
        finally
        {
            if (message == PInvoke.WM_NCDESTROY)
            {
                s_windows.Remove(hwnd);
            }
        }
    }
}
