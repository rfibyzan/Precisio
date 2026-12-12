using Precisio.App.Resources;
using Precisio.App.Editor;
using Precisio.App.Ui;
using Precisio.Core.Input;
using Precisio.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App;

internal static unsafe class Program
{
    [STAThread]
    private static int Main()
    {
        // The language first: every message below, even the one about the Windows version, is in it.
        AppSettings settings = SettingsStorage.Load();
        Localization.Apply(settings.Language);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            PInvoke.MessageBox(default, Strings.RequiresWindows10, Strings.AppTitle, MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONERROR);
            return 1;
        }

        // The manifest already asks for this; setting it again covers hosts that ignore the manifest.
        PInvoke.SetProcessDpiAwarenessContext((DPI_AWARENESS_CONTEXT)(nint)(-4)); // PER_MONITOR_AWARE_V2
        GdiPlus.Start();
        try
        {
            MainWindow window = MainWindow.Show(settings);
            RunMessageLoop(window);
        }
        catch (Exception exception) when (Window.UnhandledException is null)
        {
            Report(exception);
            return 1;
        }
        finally
        {
            GdiPlus.Stop();
        }

        if (Window.UnhandledException is { } unhandled)
        {
            Report(unhandled);
            return 1;
        }

        return 0;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
    private static void RunMessageLoop(MainWindow window)
    {
        MSG message;
        while (PInvoke.GetMessage(&message, default, 0, 0) > 0)
        {
            if (IsOwnSyntheticClick(message.message))
            {
                continue;
            }

            if (EditorWindow.TranslateShortcut(&message))
            {
                continue;
            }

            // Gives the main window, the editor and Pengaturan dialog-style keyboard handling: Tab, Shift+Tab, Enter,
            // Esc, arrows within a group. Not the location picker: it reads Esc itself, which the dialog manager
            // would turn into IDCANCEL.
            HWND root = PInvoke.GetAncestor(message.hwnd, GET_ANCESTOR_FLAGS.GA_ROOT);
            bool dialogLike = root == window.Handle || (EditorWindow.Current is { } editor && root == editor.Handle)
                || (SettingsWindow.Current is { } settings && root == settings.Handle);
            if (dialogLike && PInvoke.IsDialogMessage(root, &message))
            {
                continue;
            }

            PInvoke.TranslateMessage(&message);
            PInvoke.DispatchMessage(&message);
        }
    }

    /// <summary>
    /// The auto clicker stamps its input with <see cref="InputTag"/>. Dropping those clicks when they land on
    /// Precisio's own windows means a click at the cursor never presses Stop, Start or anything else here.
    /// </summary>
    internal static bool IsOwnSyntheticClick(uint message)
    {
        bool isClick = message is (>= PInvoke.WM_LBUTTONDOWN and <= PInvoke.WM_MBUTTONDBLCLK)
            or (>= PInvoke.WM_XBUTTONDOWN and <= PInvoke.WM_XBUTTONDBLCLK)
            or (>= PInvoke.WM_NCLBUTTONDOWN and <= PInvoke.WM_NCMBUTTONDBLCLK)
            or (>= PInvoke.WM_NCXBUTTONDOWN and <= PInvoke.WM_NCXBUTTONDBLCLK);
        return isClick && (nuint)PInvoke.GetMessageExtraInfo().Value == InputTag.Value;
    }

    private static void Report(Exception exception) =>
        PInvoke.MessageBox(default, exception.Message, Strings.UnexpectedErrorTitle,
            MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONERROR);
}
