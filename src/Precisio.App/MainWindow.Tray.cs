using Precisio.App.Editor;
using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Recording;
using Precisio.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App;

/// <summary>Minimize to tray and the tray icon; see docs/superpowers/specs/2026-12-12-tray-design.md.</summary>
internal sealed unsafe partial class MainWindow
{
    /// <summary>TrackPopupMenuEx: either mouse button picks an item, as menus opened with a right click do.</summary>
    private const uint TpmRightButton = 0x0002;

    private TrayStatus TrayStatusNow() =>
        _recording is not null ? TrayStatus.Recording
        : _macroSession is not null ? TrayStatus.Playing
        : _session is not null ? TrayStatus.Clicking
        : TrayStatus.Idle;

    /// <summary>
    /// Swaps the minimized window's taskbar button for the tray icon. Without the icon (no taskbar to take it)
    /// the window stays minimized on the taskbar, so Precisio is never out of sight.
    /// </summary>
    private void HideToTray()
    {
        if (_minimizeToTray && PInvoke.IsIconic(Handle) && PInvoke.IsWindowVisible(Handle)
            && _tray!.Show(TrayStatusNow()))
        {
            // The editor and Pengaturan belong to this window: Windows hid them with the minimize, and shows them
            // with the restore.
            PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_HIDE);
        }
    }

    /// <summary>Shows the window again; WM_WINDOWPOSCHANGED takes the tray icon away.</summary>
    /// <param name="activate">
    /// Bring it to the front: only after a click or a key on the tray icon, which lets Precisio do that.
    /// </param>
    private void RevealFromTray(bool activate)
    {
        if (!PInvoke.IsWindowVisible(Handle))
        {
            PInvoke.ShowWindow(Handle, activate ? SHOW_WINDOW_CMD.SW_RESTORE : SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        }

        if (activate)
        {
            // While Pengaturan is open this window is disabled; Pengaturan is where the keyboard belongs.
            PInvoke.SetForegroundWindow(SettingsWindow.Current?.Handle ?? Handle);
        }
    }

    private void OnTrayMessage(WPARAM wParam, LPARAM lParam)
    {
        // Version 4: the event in the low word of lParam, the anchor point in wParam.
        switch ((uint)(lParam.Value & 0xFFFF))
        {
            case Native.NIN_SELECT:
            case Native.NIN_KEYSELECT:
                RevealFromTray(activate: true);
                break;
            case PInvoke.WM_CONTEXTMENU:
                ShowTrayMenu((short)(wParam.Value & 0xFFFF), (short)((wParam.Value >> 16) & 0xFFFF));
                break;
        }
    }

    private void ShowTrayMenu(int x, int y)
    {
        HMENU menu = PInvoke.CreatePopupMenu();
        AddMenuItem(menu, TrayShowId, Strings.TrayShow);
        if (IsRunning)
        {
            AddMenuItem(menu, TrayStopId, _recording is not null ? Strings.TrayStopRecording : Strings.TrayStop);
        }

        PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, (PCWSTR)null);
        AddMenuItem(menu, TrayExitId, Strings.TrayExit);
        PInvoke.SetMenuDefaultItem(menu, TrayShowId, 0);

        // A tray menu closes on a click elsewhere only while its window is in front, hidden or not; the click on
        // the icon lets Precisio come to the front. WM_NULL afterwards makes the next click on the icon work at once.
        PInvoke.SetForegroundWindow(Handle);
        int chosen = Modal(() => (int)PInvoke.TrackPopupMenuEx(menu, Native.TPM_RETURNCMD | TpmRightButton, x, y,
            Handle, null));
        PInvoke.PostMessage(Handle, PInvoke.WM_NULL, 0, 0);
        PInvoke.DestroyMenu(menu);

        switch (chosen)
        {
            case TrayShowId:
                RevealFromTray(activate: true);
                break;
            case TrayStopId when _recording is not null:
                // The right click on the icon and the click on this item were recorded too.
                StopRecording(RecordingCut.MenuOpen);
                break;
            case TrayStopId:
                _session?.Stop();
                _macroSession?.Stop();
                break;
            case TrayExitId:
                if (EditorWindow.Current is not null)
                {
                    RevealFromTray(activate: true); // Its "save the changes?" question has to be seen.
                }

                PInvoke.PostMessage(Handle, PInvoke.WM_CLOSE, 0, 0);
                break;
        }
    }

    private static void AddMenuItem(HMENU menu, int id, string text)
    {
        fixed (char* chars = text)
        {
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, (nuint)id, chars);
        }
    }

    /// <summary>Keeps where the window is while it is not minimized; a minimized window's place is off screen.</summary>
    private void RememberPosition()
    {
        if (!PInvoke.IsIconic(Handle) && PInvoke.GetWindowRect(Handle, out RECT rect))
        {
            _position = new WindowPosition(rect.left, rect.top);
        }
    }
}
