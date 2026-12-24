using System.Globalization;
using Precisio.App.Editor;
using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Clicking;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using Precisio.Core.Recording;
using Precisio.Core.Settings;
using Precisio.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App;

/// <summary>The main window: the auto clicker. Layout and colours follow docs/design/Precisio-UI.figcraft.</summary>
/// <remarks>Needs Windows 10 version 1809: per-monitor DPI APIs. <see cref="Program"/> checks before creating it.</remarks>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe partial class MainWindow : Window
{
    private const string ClassName = "Precisio.Main";

    private const WINDOW_STYLE Style = WINDOW_STYLE.WS_OVERLAPPED | WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU
        | WINDOW_STYLE.WS_MINIMIZEBOX | WINDOW_STYLE.WS_CLIPCHILDREN;

    private const uint ClickerFinishedMessage = PInvoke.WM_APP + 1;
    private const uint HotkeyMessage = PInvoke.WM_APP + 2;
    private const uint MacroFinishedMessage = PInvoke.WM_APP + 3;

    /// <summary>Posted when the editor closes, so its rows are garbage by the time the GC runs.</summary>
    private const uint EditorGoneMessage = PInvoke.WM_APP + 4;

    /// <summary>Clicks and keys on the tray icon.</summary>
    private const uint TrayMessage = PInvoke.WM_APP + 5;

    /// <summary>Posted from a minimize, to hide the window once the minimize is over.</summary>
    private const uint HideToTrayMessage = PInvoke.WM_APP + 6;

    private const int TrayShowId = 1;
    private const int TrayStopId = 2;
    private const int TrayExitId = 3;

    /// <summary>Esc with each combination of Alt, Ctrl, Shift and Win (the MOD_* bits 1-8) takes the id first + bits.</summary>
    private const int EmergencyFallbackFirstId = 0x10;
    private const int EmergencyFallbackCount = 16;
    private const nuint StatusTimer = 1;
    private const uint StatusRefreshMs = 250;

    private const int IdOk = 1;
    private const int IdCancel = 2;
    private const int StaticId = 0xFFFF;

    private readonly List<OwnerButton> _buttons = [];
    private readonly List<TextField> _fields = [];

    private OwnerButton _tabAutoClicker = null!;
    private OwnerButton _tabMacro = null!;
    private TextField _hours = null!;
    private TextField _minutes = null!;
    private TextField _seconds = null!;
    private TextField _milliseconds = null!;
    private TextField _intervalJitter = null!;
    private OwnerButton _buttonSelect = null!;
    private OwnerButton _clickTypeSelect = null!;
    private OwnerButton _repeatUntilStopped = null!;
    private OwnerButton _repeatCountMode = null!;
    private TextField _repeatCount = null!;
    private OwnerButton _positionCursor = null!;
    private OwnerButton _positionFixed = null!;
    private TextField _x = null!;
    private TextField _y = null!;
    private TextField _positionJitter = null!;
    private OwnerButton _pick = null!;
    private OwnerButton _start = null!;

    /// <summary>What was saved last time: the starting values, and what stays when a value cannot be read now.</summary>
    private readonly AppSettings _settings;

    private Palette _palette = AppTheme.Palette;
    private Fonts _fonts = null!;
    private uint _dpi = 96;

    /// <summary>Created in <see cref="Initialize"/>; messages sent while the window is being created find it null.</summary>
    private TitleBar? _titleBar;

    private MouseButton _mouseButton = MouseButton.Left;
    private ClickType _clickType = ClickType.Single;
    private RepeatMode _repeatMode = RepeatMode.UntilStopped;
    private PositionMode _positionMode = PositionMode.Cursor;

    private ClickerSession? _session;
    private ClickerSession? _lastSession;
    private HotkeyFilter _hotkeys = null!;
    private HotkeyBindings _bindings = HotkeyBindings.Default;

    /// <summary>The hotkey field capturing keys, read by the hook thread; zero when none is.</summary>
    private nint _captureTarget;
    private KeyboardHook? _keyboardHook;
    private bool _alwaysOnTop;
    private bool _minimizeToTray;
    private bool _showFastIntervalWarning;

    /// <summary>Created in <see cref="Initialize"/>; there only while the window hides in the tray.</summary>
    private TrayIcon? _tray;

    /// <summary>Explorer broadcasts this when it starts again, with a new taskbar and no tray icons.</summary>
    private uint _taskbarCreated;

    /// <summary>The window's place the last time it was not minimized: what is saved, even from the tray.</summary>
    private WindowPosition? _position;

    /// <summary>How many dialogs or menus with their own message loop are open; see <see cref="Modal{T}"/>.</summary>
    private int _modalDepth;
    private SettingsPage? _settingsPage;

    /// <summary>The macro editor while it is in front of the Macro tab, also under Pengaturan.</summary>
    private EditorPage? _editorPage;

    /// <summary>The editor's history and selection for <see cref="_document"/>, once it was opened for it.</summary>
    private EditorSession? _editing;

    /// <summary>What <see cref="StatusMessage"/> shows until a field changes, another page shows or something starts.</summary>
    private Message? _message;

    private MainWindow(AppSettings settings)
    {
        _settings = settings;
    }

    private enum Tone
    {
        Warning,
        Error,
    }

    /// <summary>The auto clicker, a playback or a recording is going on: the tabs and the forms are locked.</summary>
    private bool IsRunning => _session is not null || _macroSession is not null || _recording is not null;

    /// <param name="settings">From <c>settings.json</c>; their language is already applied (<see cref="Localization"/>).</param>
    public static MainWindow Show(AppSettings settings)
    {
        RegisterClass(ClassName, ArrowCursor);
        AppTheme.Choice = settings.Theme;
        var window = new MainWindow(settings);
        window.Create(ClassName, Strings.AppTitle, Style, default,
            PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, 0, 0);
        window.Initialize();
        PInvoke.ShowWindow(window.Handle, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
        return window;
    }

    private void Initialize()
    {
        _dpi = PInvoke.GetDpiForWindow(Handle);
        _fonts = new Fonts(_dpi);
        WindowTheme.ApplyTitleBar(Handle, _palette);
        _mouseButton = _settings.AutoClicker.Button;
        _clickType = _settings.AutoClicker.ClickType;
        _repeatMode = _settings.AutoClicker.RepeatMode;
        _positionMode = _settings.AutoClicker.PositionMode;
        _speed = _settings.Playback.Speed;
        _playbackMode = _settings.Playback.RepeatMode;
        _bindings = _settings.Hotkeys;
        _minimizeToTray = _settings.MinimizeToTray;
        _position = _settings.MainWindow;
        _tray = new TrayIcon(Handle, TrayMessage);
        _taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");
        _hotkeys = new HotkeyFilter(_bindings.ToDictionary(), new AsyncKeyState());
        _keyboardHook = new KeyboardHook(OnKey);
        WarnIfHotkeysShared();

        // Before the other controls: creation order is the Tab order.
        _titleBar = new TitleBar(Handle,
            TitleButtons.Back | TitleButtons.Settings | TitleButtons.Pin | TitleButtons.Minimize | TitleButtons.Close,
            resizable: false, firstId: 50, OnTitleButton)
        {
            Title = Strings.AppTitle,
            MinimizesToTray = _minimizeToTray,
        };
        _titleBar.ApplyFrame();
        CreateControls();

        UpdateEnabledState();
        UpdateFastIntervalWarning();
        Layout();
        (int width, int height) = WindowSize();
        PInvoke.SetWindowPos(Handle, default, 0, 0, width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        RestorePosition();
        if (_settings.AlwaysOnTop)
        {
            SetAlwaysOnTop(true);
        }
    }

    protected override LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        if (message is PInvoke.WM_LBUTTONDOWN or PInvoke.WM_NCLBUTTONDOWN)
        {
            // A click outside a key field cancels its capture, also here, where the click moves no focus.
            _settingsPage?.CancelCapture();
            _editorPage?.CancelCapture();
        }

        if (_titleBar is not null && _titleBar.TryHandleMessage(message, wParam, lParam, out LRESULT handled))
        {
            return handled;
        }

        if (message == _taskbarCreated && _taskbarCreated != 0)
        {
            if (_tray?.Restore() == false)
            {
                PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_SHOWMINNOACTIVE); // Never leave Precisio unseen.
            }

            return default;
        }

        switch (message)
        {
            case PInvoke.WM_ERASEBKGND:
                return (LRESULT)1;

            case PInvoke.WM_SIZE when wParam.Value == PInvoke.SIZE_MINIMIZED && _minimizeToTray:
                PInvoke.PostMessage(Handle, HideToTrayMessage, 0, 0);
                return default;

            case HideToTrayMessage:
                HideToTray();
                return default;

            case PInvoke.WM_WINDOWPOSCHANGED
                when (((WINDOWPOS*)lParam.Value)->flags & SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW) != 0:
                // Shown again, whichever way, and the taskbar button with it. Not WM_SHOWWINDOW: restoring a hidden
                // minimized window does not send it.
                _tray?.Hide();
                break; // DefWindowProc turns this into WM_SIZE and WM_MOVE.

            case PInvoke.WM_MOVE:
                RememberPosition();
                break;

            case TrayMessage:
                OnTrayMessage(wParam, lParam);
                return default;

            case PInvoke.WM_PAINT:
                Paint();
                return default;

            case PInvoke.WM_DRAWITEM:
                if (_titleBar?.TryDrawItem((DRAWITEMSTRUCT*)lParam.Value, _palette, _fonts, _dpi) != true)
                {
                    DrawButton((DRAWITEMSTRUCT*)lParam.Value);
                }

                return (LRESULT)1;

            case PInvoke.WM_CTLCOLORBTN:
                return ButtonPainter.EraseColor((HDC)(nint)wParam.Value, _buttons.Find(b => b.Hwnd == (HWND)lParam.Value)?.Kind, _palette);

            case PInvoke.WM_CTLCOLOREDIT:
            case PInvoke.WM_CTLCOLORSTATIC:
                return FieldPainter.ColorEdit((HDC)(nint)wParam.Value, enabled: message == PInvoke.WM_CTLCOLOREDIT, _palette);

            case PInvoke.WM_COMMAND:
                if (_titleBar?.TryCommand((int)(wParam.Value & 0xFFFF), (uint)((wParam.Value >> 16) & 0xFFFF)) != true)
                {
                    OnCommand((int)(wParam.Value & 0xFFFF), (uint)((wParam.Value >> 16) & 0xFFFF));
                }

                return default;

            case PInvoke.WM_LBUTTONDOWN:
                FocusFieldAt((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
                return default;

            case HotkeyMessage:
                OnHotkey((HotkeyAction)wParam.Value);
                return default;

            case PInvoke.WM_HOTKEY when wParam.Value - EmergencyFallbackFirstId < EmergencyFallbackCount:
                if (_hotkeys.ShouldHonorRegisteredEmergency((uint)PInvoke.GetMessageTime()))
                {
                    OnHotkey(HotkeyAction.Emergency);
                }

                return default;

            case PInvoke.WM_TIMER when wParam.Value == StatusTimer:
                if (_recording is { } recording)
                {
                    recording.Drain();
                    if (recording.IsFull)
                    {
                        StopRecording(RecordingCut.None);
                        return default;
                    }
                }

                InvalidateStatus();
                return default;

            case ClickerFinishedMessage:
                OnClickerFinished();
                return default;

            case MacroFinishedMessage:
                OnMacroFinished();
                return default;

            case PInvoke.WM_SETTINGCHANGE when WindowTheme.IsColorSchemeChange(lParam):
                ApplyTheme(); // Each window hears this itself; the others follow on their own.
                _tray?.Refresh(); // The taskbar may have changed mode too.
                return default;

            case PInvoke.WM_DPICHANGED:
                OnDpiChanged((uint)((wParam.Value >> 16) & 0xFFFF), (RECT*)lParam.Value);
                return default;

            case EditorGoneMessage:
                EditorPage.ReturnMemory();
                return default;

            case PInvoke.WM_ENDSESSION when wParam.Value != 0:
                // Logoff or shutdown ends the process without WM_CLOSE.
                SettingsStorage.TrySave(CurrentSettings());
                return default;

            case PInvoke.WM_CLOSE:
                CloseWindow();
                return default;

            case PInvoke.WM_DESTROY:
                _tray?.Hide();
                UnregisterEmergencyFallback();
                _keyboardHook?.Dispose();
                _fonts.Dispose();
                PInvoke.PostQuitMessage(0);
                return default;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    /// <summary>Closes Precisio, unless the user keeps it open to save the macro.</summary>
    private void CloseWindow()
    {
        // An open dialog pumps messages, so a close from the taskbar gets here behind it: answer the dialog first.
        // Pengaturan counts as one of them, but closes with the window.
        if (_modalDepth > (_settingsPage is null ? 0 : 1))
        {
            return;
        }

        // Nothing may run behind the question, and a recording is part of what it asks about.
        StopRecording(RecordingCut.WindowClose);
        _session?.StopAndWait();
        _macroSession?.StopAndWait();
        _editorPage?.CommitFocusedField();
        if (_document.IsDirty)
        {
            if (PInvoke.IsIconic(Handle) || !PInvoke.IsWindowVisible(Handle))
            {
                PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_RESTORE); // The question has to be seen.
            }

            if (!ConfirmDiscard())
            {
                return;
            }
        }

        _settingsPage?.Cancel();
        SettingsStorage.TrySave(CurrentSettings());
        EditorPage? page = _editorPage;
        _editorPage = null;
        page?.Close();
        PInvoke.DestroyWindow(Handle);
    }

    private void CreateControls()
    {
        // Creation order is the Tab order; hidden controls drop out of it.
        _creatingPage = null;
        _tabAutoClicker = AddButton(ButtonKind.Segment, () => Strings.TabAutoClicker);
        _tabMacro = AddButton(ButtonKind.Segment, () => Strings.TabMacro);
        _ = new SegmentGroup(_tabAutoClicker, _tabMacro);

        _creatingPage = Page.AutoClicker;
        AutoClickerForm saved = _settings.AutoClicker;
        _hours = AddField(AutoClickerField.Hours, () => Strings.Hours, saved.Hours, suffix: null, digitsOnly: true);
        _minutes = AddField(AutoClickerField.Minutes, () => Strings.Minutes, saved.Minutes, suffix: null, digitsOnly: true);
        _seconds = AddField(AutoClickerField.Seconds, () => Strings.Seconds, saved.Seconds, suffix: null, digitsOnly: true);
        _milliseconds = AddField(AutoClickerField.Milliseconds, () => Strings.Milliseconds, saved.Milliseconds, suffix: null, digitsOnly: true);
        _intervalJitter = AddField(AutoClickerField.IntervalJitter, () => Strings.IntervalJitter, saved.IntervalJitter, () => Strings.SuffixPlusMinusMs, digitsOnly: true);

        _buttonSelect = AddButton(ButtonKind.Select, () => ButtonName(_mouseButton), () => Strings.MouseButton);
        _clickTypeSelect = AddButton(ButtonKind.Select, () => ClickTypeName(_clickType), () => Strings.ClickType);

        _repeatUntilStopped = AddButton(ButtonKind.Radio, () => Strings.RepeatUntilStopped, () => Strings.Repeat);
        _repeatCountMode = AddButton(ButtonKind.Radio, () => Strings.RepeatCount, () => Strings.Repeat);
        _repeatCount = AddField(AutoClickerField.RepeatCount, () => Strings.RepeatCountField, saved.RepeatCount, () => Strings.SuffixTimes, digitsOnly: true);

        _positionCursor = AddButton(ButtonKind.Radio, () => Strings.PositionCursor, () => Strings.Position);
        _positionFixed = AddButton(ButtonKind.Radio, () => Strings.PositionFixed, () => Strings.Position);
        _x = AddField(AutoClickerField.X, () => "X", saved.X, suffix: null, digitsOnly: false, prefix: "X");
        _y = AddField(AutoClickerField.Y, () => "Y", saved.Y, suffix: null, digitsOnly: false, prefix: "Y");
        _positionJitter = AddField(AutoClickerField.PositionJitter, () => Strings.PositionJitterField, saved.PositionJitter, () => Strings.SuffixPlusMinusPx, digitsOnly: true);
        _pick = AddButton(ButtonKind.Outline, () => Strings.Pick);

        _start = AddButton(ButtonKind.Primary, () => _session is not null ? Strings.Stop : Strings.Start);
        _start.Hint = _bindings.StartStop?.ToString();
        SyncChoiceButtons();

        _creatingPage = Page.Macro;
        CreateMacroControls();
        ShowPage(_settings.Tab == AppTab.Macro ? Page.Macro : Page.AutoClicker);
    }

    /// <param name="label">Read now, and again when the language changes.</param>
    /// <param name="group">The heading or label painted above the control, which screen readers hear before
    /// <paramref name="label"/>: "Tombol mouse: Kiri".</param>
    private OwnerButton AddButton(ButtonKind kind, Func<string> label, Func<string>? group = null)
    {
        int id = 100 + _buttons.Count + _fields.Count;
        string text = label();
        Func<string>? name = group is null ? null : () => group() + ": " + label();
        HWND hwnd = CreateChild("BUTTON", name?.Invoke() ?? text, WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)Native.BS_OWNERDRAW, Handle, id);
        var button = new OwnerButton(hwnd, id, kind, text) { Page = _creatingPage, Label = label, AccessibleName = name };
        _buttons.Add(button);
        return button;
    }

    private TextField AddField(Enum field, Func<string> name, string text, Func<string>? suffix, bool digitsOnly, string? prefix = null)
    {
        int id = 100 + _buttons.Count + _fields.Count;
        var style = WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)Native.ES_AUTOHSCROLL;
        if (digitsOnly)
        {
            style |= (WINDOW_STYLE)Native.ES_NUMBER;
        }

        HWND nameLabel = CreateChild("STATIC", string.Empty, default, Handle, StaticId);
        HWND hwnd = CreateChild("EDIT", text, style, Handle, id);
        PInvoke.SendMessage(hwnd, Native.EM_SETLIMITTEXT, 9, 0);
        var textField = new TextField(hwnd, id, field, name, suffix) { Page = _creatingPage, NameLabel = nameLabel, Prefix = prefix };
        textField.Relabel();
        _fields.Add(textField);
        return textField;
    }

    private void OnCommand(int id, uint notification)
    {
        if (id == IdOk)
        {
            // Enter on a title button presses that button. Owner-drawn buttons are not push buttons to the dialog
            // manager, so Enter arrives here as IDOK; without this, Enter on Tutup would start the clicker.
            HWND focus = PInvoke.GetFocus();
            if (_titleBar!.Owns(focus))
            {
                PInvoke.SendMessage(focus, Native.BM_CLICK, 0, 0);
                return;
            }

            if (_settingsPage is { } settings)
            {
                settings.PressEnter();
                return;
            }

            if (_editorPage is { } editor)
            {
                if (focus == _record.Hwnd || focus == _play.Hwnd)
                {
                    PInvoke.SendMessage(focus, Native.BM_CLICK, 0, 0);
                }
                else
                {
                    editor.PressEnter();
                }

                return;
            }

            // Enter in a field.
            if (!IsRunning)
            {
                if (_page == Page.Macro)
                {
                    PlayOrStop();
                }
                else
                {
                    StartOrStop();
                }
            }

            return;
        }

        if (id == IdCancel)
        {
            if (_settingsPage is null)
            {
                _editorPage?.PressEscape();
            }

            return;
        }

        if (_fields.Find(f => f.Id == id) is { } field)
        {
            OnFieldNotification(field, notification);
            return;
        }

        if (notification != Native.BN_CLICKED || _buttons.Find(b => b.Id == id) is not { } button)
        {
            return;
        }

        if (button == _tabAutoClicker || button == _tabMacro)
        {
            SwitchPage(button == _tabMacro ? Page.Macro : Page.AutoClicker);
        }
        else if (button.Page == Page.Macro)
        {
            OnMacroCommand(button);
        }
        else if (button == _start)
        {
            StartOrStop();
        }
        else if (button == _buttonSelect)
        {
            _mouseButton = Choose(_buttonSelect,
                [(MouseButton.Left, Strings.ButtonLeft), (MouseButton.Right, Strings.ButtonRight), (MouseButton.Middle, Strings.ButtonMiddle)],
                _mouseButton);
            _buttonSelect.Relabel();
        }
        else if (button == _clickTypeSelect)
        {
            _clickType = Choose(_clickTypeSelect,
                [(ClickType.Single, Strings.ClickSingle), (ClickType.Double, Strings.ClickDouble)],
                _clickType);
            _clickTypeSelect.Relabel();
        }
        else if (button == _repeatUntilStopped || button == _repeatCountMode)
        {
            _repeatMode = button == _repeatCountMode ? RepeatMode.Count : RepeatMode.UntilStopped;
            ClearMessage();
            SyncChoiceButtons();
            UpdateEnabledState();
            if (_repeatMode == RepeatMode.Count)
            {
                PInvoke.SetFocus(_repeatCount.Edit);
            }
        }
        else if (button == _positionCursor || button == _positionFixed)
        {
            _positionMode = button == _positionFixed ? PositionMode.Fixed : PositionMode.Cursor;
            ClearMessage();
            SyncChoiceButtons();
            UpdateEnabledState();
        }
        else if (button == _pick)
        {
            PickLocation();
        }
    }

    private void OnFieldNotification(TextField field, uint notification)
    {
        switch (notification)
        {
            case Native.EN_SETFOCUS:
                PInvoke.SendMessage(field.Edit, Native.EM_SETSEL, 0, -1);
                InvalidateField(field);
                break;
            case Native.EN_KILLFOCUS:
                InvalidateField(field);
                break;
            case Native.EN_CHANGE:
                if (field.HasError)
                {
                    field.SetError(null);
                    InvalidateField(field);
                }

                ClearMessage();
                if (field.Page == Page.Macro)
                {
                    InvalidateStatus(); // "Putaran 0 dari N" follows the count.
                }
                else
                {
                    UpdateFastIntervalWarning();
                }
                break;
        }
    }

    /// <summary>
    /// Runs on the keyboard hook's own thread: decide and post, nothing else, or Windows passes the key on.
    /// </summary>
    private bool OnKey(KeyboardEvent e)
    {
        HotkeyDecision decision = _hotkeys.Handle(e);
        if (decision.Captured)
        {
            PInvoke.PostMessage((HWND)Volatile.Read(ref _captureTarget), HotkeyField.CaptureKeyMessage,
                e.Key.VirtualKey, e.IsDown ? 1 : 0);
        }
        else if (decision.Action is { } action)
        {
            PInvoke.PostMessage(Handle, HotkeyMessage, (nuint)action, 0);
        }
        else if (!decision.Swallow)
        {
            // Precisio's own hotkeys (F8 to stop, too) never end up in a recording.
            _recording?.OnKey(e);
        }

        return decision.Swallow;
    }

    private void OnHotkey(HotkeyAction action)
    {
        switch (action)
        {
            // One run at a time: each key leaves the other tool's run alone. Nor does a run start while a dialog or
            // menu is open: those pump messages, so the press would act behind them (Emergency still works).
            case HotkeyAction.StartStop when _macroSession is null && _recording is null && _modalDepth == 0:
                StartOrStop();
                break;
            case HotkeyAction.Record when _session is null && _macroSession is null && _modalDepth == 0:
                RecordOrStop(byButton: false);
                break;
            case HotkeyAction.Play when _session is null && _recording is null && _modalDepth == 0:
                PlayOrStop();
                break;
            case HotkeyAction.Emergency:
                _session?.Stop();
                _macroSession?.Stop();
                break;
        }
    }

    private void StartOrStop()
    {
        if (_session is { } running)
        {
            running.Stop();
            return;
        }

        ShowRunPage(Page.AutoClicker);
        AutoClickerFormResult result = ReadForm().Parse();
        foreach (TextField field in _fields)
        {
            Func<string>? text = null;
            foreach (FieldError error in result.Errors)
            {
                if (field.Field.Equals(error.Field))
                {
                    text = () => ErrorText(error);
                    break;
                }
            }

            field.SetError(text);
        }

        if (result.Settings is not { } settings)
        {
            FieldError first = result.Errors[0];
            RevealFromTray(activate: false); // Started by a hotkey from the tray: the error must be seen.
            _message = new Message(() => ErrorText(first), Tone.Error);
            RedrawAll();
            PInvoke.SetFocus(_fields.First(f => f.Field.Equals(first.Field)).Edit);
            return;
        }

        _message = null;
        _session = ClickerSession.Start(settings, () => PInvoke.PostMessage(Handle, ClickerFinishedMessage, 0, 0));
        BeginRun();
    }

    /// <summary>
    /// Brings the tab of a run about to start to the front: a hotkey can start either tool from either tab, and the
    /// tabs lock during a run, so its Stop button, status and any field error must be on the tab in view. The editor
    /// closes for it.
    /// </summary>
    private void ShowRunPage(Page page)
    {
        CloseEditor();
        if (page == _page)
        {
            return;
        }

        ClearMessage();
        ShowPage(page);
        UpdateEnabledState();
        Layout();
        RedrawAll();
    }

    /// <summary>Drops the last message: it was about something that has changed since.</summary>
    private void ClearMessage()
    {
        if (_message is not null)
        {
            _message = null;
            InvalidateStatus();
        }
    }

    /// <summary>Shows a dialog or menu that runs its own message loop; hotkeys do not start a run meanwhile.</summary>
    private T Modal<T>(Func<T> show)
    {
        _modalDepth++;
        try
        {
            return show();
        }
        finally
        {
            _modalDepth--;
        }
    }

    /// <summary>Arms the emergency stop and the status refresh for a run that just started.</summary>
    private void BeginRun()
    {
        // Esc stops everything from anywhere, but only while something runs: it is too common a key to hold otherwise.
        _hotkeys.EmergencyArmed = true;

        // The hook does not see keys while an elevated window is in front; RegisterHotKey does. A press the hook
        // swallowed never reaches it, so this only fires when the hook missed the press. RegisterHotKey matches the
        // modifiers exactly, counting keys a macro holds down, so take Esc with every combination of them, as the
        // hook does. Windows refuses some (Ctrl+Shift+Esc stays Task Manager's); the rest are enough.
        KeyChord emergency = _bindings.Emergency;
        uint key = emergency.Keys[^1].VirtualKey;
        uint required = HotkeyBindings.RegisterModifiers(emergency);
        for (int modifiers = 0; modifiers < EmergencyFallbackCount; modifiers++)
        {
            if ((modifiers & required) == required)
            {
                PInvoke.RegisterHotKey(Handle, EmergencyFallbackFirstId + modifiers,
                    HOT_KEY_MODIFIERS.MOD_NOREPEAT | (HOT_KEY_MODIFIERS)modifiers, key);
            }
        }

        PInvoke.SetTimer(Handle, StatusTimer, StatusRefreshMs, null);
        UpdateEnabledState();
    }

    /// <summary>Disarms what <see cref="BeginRun"/> armed, once the run's session is cleared.</summary>
    private void EndRun()
    {
        PInvoke.KillTimer(Handle, StatusTimer);
        _hotkeys.EmergencyArmed = false;
        UnregisterEmergencyFallback();
        UpdateEnabledState();
    }

    private void UnregisterEmergencyFallback()
    {
        for (int modifiers = 0; modifiers < EmergencyFallbackCount; modifiers++)
        {
            PInvoke.UnregisterHotKey(Handle, EmergencyFallbackFirstId + modifiers);
        }
    }

    private void OnClickerFinished()
    {
        if (_session is not { } session)
        {
            return;
        }

        _session = null;
        _lastSession = session;
        EndRun();

        if (session.Failure is InputInjectionFailedException)
        {
            Modal(() => PInvoke.MessageBox(Handle, Strings.InjectionFailedBody, Strings.InjectionFailedTitle,
                MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONWARNING));
        }
        else if (session.Failure is { } failure)
        {
            throw new InvalidOperationException("The auto clicker stopped unexpectedly.", failure);
        }
    }

    private AutoClickerForm ReadForm() => new()
    {
        Hours = _hours.Text,
        Minutes = _minutes.Text,
        Seconds = _seconds.Text,
        Milliseconds = _milliseconds.Text,
        IntervalJitter = _intervalJitter.Text,
        Button = _mouseButton,
        ClickType = _clickType,
        RepeatMode = _repeatMode,
        RepeatCount = _repeatCount.Text,
        PositionMode = _positionMode,
        X = _x.Text,
        Y = _y.Text,
        PositionJitter = _positionJitter.Text,
    };

    private void UpdateFastIntervalWarning()
    {
        bool show = ReadForm().Parse().Settings is { IsBelowRecommendedInterval: true };
        if (show != _showFastIntervalWarning)
        {
            _showFastIntervalWarning = show;
            Layout();
            RedrawAll();
        }
    }

    private void UpdateEnabledState()
    {
        bool idle = !IsRunning;
        foreach (TextField field in _fields)
        {
            bool enabled = idle && field.Field switch
            {
                AutoClickerField.RepeatCount => _repeatMode == RepeatMode.Count,
                AutoClickerField.X or AutoClickerField.Y or AutoClickerField.PositionJitter => _positionMode == PositionMode.Fixed,
                PlaybackField.RepeatCount => _playbackMode == PlaybackRepeatMode.Count,
                PlaybackField.DurationMinutes => _playbackMode == PlaybackRepeatMode.ForDuration,
                _ => true,
            };
            SetEnabled(field.Edit, enabled);
            if (idle && !enabled)
            {
                field.SetError(null); // Another choice left it out, so it no longer matters.
            }
        }

        foreach (OwnerButton button in _buttons)
        {
            // Each run button stays live during its own run, to stop it.
            bool enabled = button == _start ? _macroSession is null && _recording is null
                : button == _record ? _session is null && _macroSession is null
                : button == _play ? _session is null && _recording is null && _document.Macro.Steps.Count > 0
                : button == _macroSave ? idle && _document.CanSave
                : idle && (button != _pick || _positionMode == PositionMode.Fixed);
            SetEnabled(button.Hwnd, enabled);
        }

        UpdateRunButton(_start, _session is not null);
        UpdateRunButton(_record, _recording is not null);
        _play.Kind = _editorPage is not null && _macroSession is null ? ButtonKind.Outline : ButtonKind.Primary;
        UpdateRunButton(_play, _macroSession is not null);

        // Pengaturan covers the tabs, which would hide a run's Stop button behind it. A run stays on its page, too.
        _titleBar?.SetEnabled(TitleButtons.Settings, idle);
        _titleBar?.SetEnabled(TitleButtons.Back, idle);
        _tray?.SetStatus(TrayStatusNow());
        RedrawAll();
    }

    /// <summary>A run button says and shows what it does now: start, or stop its own run.</summary>
    private static void UpdateRunButton(OwnerButton button, bool running)
    {
        button.Danger = running;
        button.Relabel();
    }

    private void SetEnabled(HWND hwnd, bool enabled)
    {
        if (!enabled && PInvoke.GetFocus() == hwnd)
        {
            // A disabled control cannot keep the focus; keep it somewhere useful for the keyboard.
            OwnerButton runButton = _page == Page.AutoClicker ? _start : _recording is not null ? _record : _play;
            PInvoke.SetFocus(PInvoke.IsWindowEnabled(runButton.Hwnd) ? runButton.Hwnd : Handle);
        }

        PInvoke.EnableWindow(hwnd, enabled);
    }

    private void SyncChoiceButtons()
    {
        _repeatUntilStopped.Checked = _repeatMode == RepeatMode.UntilStopped;
        _repeatCountMode.Checked = _repeatMode == RepeatMode.Count;
        _positionCursor.Checked = _positionMode == PositionMode.Cursor;
        _positionFixed.Checked = _positionMode == PositionMode.Fixed;
    }

    private T Choose<T>(OwnerButton anchor, (T Value, string Text)[] options, T current)
        where T : struct, Enum =>
        PopupChoice.Choose(Handle, anchor.Hwnd, options, current, _palette, _fonts, Modal);

    private void PickLocation()
    {
        LocationPicker.Show(point =>
        {
            if (point is { } picked)
            {
                PInvoke.SetWindowText(_x.Edit, picked.X.ToString(CultureInfo.InvariantCulture));
                PInvoke.SetWindowText(_y.Edit, picked.Y.ToString(CultureInfo.InvariantCulture));
            }

            PInvoke.SetForegroundWindow(Handle);
            PInvoke.SetFocus(_pick.Hwnd);
        });
    }

    private void SetAlwaysOnTop(bool alwaysOnTop)
    {
        _alwaysOnTop = alwaysOnTop;
        PInvoke.SetWindowPos(Handle, _alwaysOnTop ? HWND.HWND_TOPMOST : HWND.HWND_NOTOPMOST, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        _titleBar!.Pinned = _alwaysOnTop;
    }

    private void OnTitleButton(TitleButtons button)
    {
        if (button == TitleButtons.Pin)
        {
            // Pin and "Selalu di atas" are one setting; Pin keeps it at once, without Pengaturan.
            SetAlwaysOnTop(!_alwaysOnTop);
            SettingsStorage.TrySave(CurrentSettings());
        }
        else if (button == TitleButtons.Settings)
        {
            OpenSettings();
        }
        else if (button == TitleButtons.Back)
        {
            CloseEditor();
        }
    }

    /// <summary>
    /// Shows Pengaturan in place of the tabs or the editor; ⚙ again cancels it. Like a dialog, hotkeys start nothing meanwhile
    /// (the emergency stop still works), and Pin waits for Simpan, which owns "Selalu di atas" while it is open.
    /// </summary>
    private void OpenSettings()
    {
        if (_settingsPage is { } open)
        {
            open.Cancel();
            return;
        }

        if (IsRunning)
        {
            return;
        }

        _editorPage?.CommitFocusedField();
        _modalDepth++;
        ClearMessage();
        ShowControls(settings: true);
        _titleBar!.SettingsActive = true;
        _titleBar.SetEnabled(TitleButtons.Pin, false);
        var current = new SettingsChoice(AppTheme.Choice, Localization.Choice, _alwaysOnTop, _minimizeToTray, _bindings);
        _settingsPage = SettingsPage.Open(Handle, SettingsBounds(), current, _palette, _fonts, _dpi, ApplySettings,
            SetCaptureTarget, CloseSettings);
        UpdateTitle();
        Layout();
        RedrawAll();
    }

    /// <summary>Names the view in front in the title bar: Pengaturan, the editor with its macro, or Precisio.</summary>
    private void UpdateTitle()
    {
        EditorPage? editor = _settingsPage is null ? _editorPage : null;
        _titleBar!.Title = _settingsPage is not null ? Strings.TitleSettings
            : editor is not null ? Strings.EditorTitle
            : Strings.AppTitle;
        _titleBar.Detail = editor is not null ? _document.FileName ?? Strings.MacroUntitled : null;
        _titleBar.Unsaved = editor is not null && _document.IsDirty;
        _titleBar.ShowBack = editor is not null;
        _titleBar.Invalidate();
        if (editor is not null)
        {
            // Screen readers hear the page's window text on the way into it; the dot is only for the eye.
            PInvoke.SetWindowText(editor.Handle, Strings.EditorTitle + ": " + _titleBar.Detail
                + (_document.IsDirty ? ", " + Strings.EditorUnsaved : string.Empty));
        }
    }

    /// <summary>Everything below the title bar.</summary>
    private RECT SettingsBounds() =>
        new() { top = _titleBar!.Bottom(_dpi), right = S(ClientWidth), bottom = S(ClientHeight) };

    /// <summary>What the editor covers: between the title bar and the run buttons.</summary>
    private RECT EditorBounds() =>
        new() { top = _titleBar!.Bottom(_dpi), right = S(ClientWidth), bottom = S(FooterTop) };

    /// <summary>Pengaturan is going: the tab or the editor it covered comes back, and the focus returns to ⚙.</summary>
    private void CloseSettings()
    {
        SetCaptureTarget(null);
        _modalDepth--;
        _settingsPage = null;
        _titleBar!.SettingsActive = false;
        _titleBar.SetEnabled(TitleButtons.Pin, true);
        ShowControls();
        UpdateTitle();
        Layout();
        RedrawAll();
        _titleBar.Focus(TitleButtons.Settings);
    }

    /// <summary>Sends every physical key to <paramref name="field"/> while it chooses a hotkey; null ends that.</summary>
    private void SetCaptureTarget(HWND? field)
    {
        // The target is set before capturing starts, and capturing ends before it is cleared, so the hook never
        // posts to nothing.
        if (field is { } target)
        {
            Volatile.Write(ref _captureTarget, (nint)target);
            _hotkeys.Capturing = true;
        }
        else
        {
            _hotkeys.Capturing = false;
            Volatile.Write(ref _captureTarget, 0);
        }
    }

    private void ApplySettings(SettingsChoice choice)
    {
        (ThemeChoice theme, LanguageChoice language, bool alwaysOnTop, bool minimizeToTray, HotkeyBindings hotkeys) = choice;
        _minimizeToTray = minimizeToTray;
        _titleBar!.MinimizesToTray = minimizeToTray;
        if (hotkeys != _bindings)
        {
            ApplyHotkeys(hotkeys);
        }

        if (theme != AppTheme.Choice)
        {
            AppTheme.Choice = theme;
            ApplyTheme();
        }

        // Ikuti Windows may give another language than at start, even when the choice is the same.
        AppLanguage shown = Localization.Language;
        Localization.Apply(language);
        if (Localization.Language != shown)
        {
            ApplyLanguage();
        }

        if (alwaysOnTop != _alwaysOnTop)
        {
            SetAlwaysOnTop(alwaysOnTop);
        }

        try
        {
            SettingsStorage.Save(CurrentSettings());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Modal(() => PInvoke.MessageBox(Handle,
                string.Format(CultureInfo.CurrentCulture, Strings.SettingsSaveFailed, SettingsStorage.FilePath, error.Message),
                Strings.SettingsSaveFailedTitle, MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONWARNING));
        }
    }

    private void ApplyHotkeys(HotkeyBindings hotkeys)
    {
        _bindings = hotkeys;
        _hotkeys.SetBindings(hotkeys.ToDictionary());
        _start.Hint = hotkeys.StartStop?.ToString();
        _record.Hint = hotkeys.Record?.ToString();
        _play.Hint = hotkeys.Play?.ToString();
        WarnIfHotkeysShared();
        _editorPage?.HotkeysChanged();
        Layout(); // The empty Macro tab names the record hotkey, on one line or two.
        RedrawAll();
    }

    /// <summary>
    /// The hook wins over hotkeys other programs registered, so a clash only costs that program its hotkey.
    /// Registering and releasing at once is the only way to find out whether one has.
    /// </summary>
    private void WarnIfHotkeysShared()
    {
        foreach (KeyChord? chord in new[] { _bindings.StartStop, _bindings.Record, _bindings.Play })
        {
            if (chord is not null && HotkeyProbe.IsTakenElsewhere(Handle, chord))
            {
                _message = new Message(() => string.Format(CultureInfo.CurrentCulture, Strings.HotkeyShared, chord), Tone.Warning);
                return;
            }
        }
    }

    /// <summary>
    /// Shows every text in <see cref="Localization.Language"/>: the controls read their labels again, and what is
    /// painted reads <see cref="Strings"/> at each paint. Nothing runs meanwhile: Pengaturan was open.
    /// </summary>
    private void ApplyLanguage()
    {
        _titleBar!.Relabel();
        PInvoke.SetWindowText(Handle, Strings.AppTitle);
        foreach (OwnerButton button in _buttons)
        {
            button.Relabel();
        }

        foreach (TextField field in _fields)
        {
            field.Relabel();
        }

        _editorPage?.ApplyLanguage();
        UpdateTitle();
        UpdateMacroWarning();
        _tray?.Refresh();
        Layout();
        RedrawAll();
    }

    private void ApplyTheme()
    {
        _palette = AppTheme.Palette;
        WindowTheme.ApplyTitleBar(Handle, _palette);
        _editorPage?.SetTheme(_palette, _fonts, _dpi, EditorBounds());
        _settingsPage?.SetTheme(_palette, _fonts, _dpi, SettingsBounds());
        RedrawAll();
    }

    /// <summary>Everything to remember, as it is now.</summary>
    private AppSettings CurrentSettings()
    {
        RememberPosition();
        return new AppSettings
        {
            Theme = AppTheme.Choice,
            Language = Localization.Choice,
            AlwaysOnTop = _alwaysOnTop,
            MinimizeToTray = _minimizeToTray,
            Tab = _page == Page.Macro ? AppTab.Macro : AppTab.AutoClicker,
            MainWindow = _position,
            AutoClicker = ReadForm(),
            Playback = ReadPlaybackForm(),
            Hotkeys = _bindings,
        };
    }

    /// <summary>
    /// Moves the window to where it was, if the middle of its title bar is still on a monitor there; otherwise
    /// Windows' own position stays.
    /// </summary>
    private void RestorePosition()
    {
        if (_settings.MainWindow is not { } saved)
        {
            return;
        }

        PInvoke.GetWindowRect(Handle, out RECT rect);
        var caption = new System.Drawing.Point(saved.X + (rect.right - rect.left) / 2, saved.Y + S(TitleBar.Height) / 2);
        if (PInvoke.MonitorFromPoint(caption, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONULL).IsNull)
        {
            return;
        }

        PInvoke.SetWindowPos(Handle, default, saved.X, saved.Y, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    private void OnDpiChanged(uint dpi, RECT* suggested)
    {
        _dpi = dpi;
        Fonts old = _fonts;
        _fonts = new Fonts(dpi);
        _editorPage?.SetTheme(_palette, _fonts, _dpi, EditorBounds());
        _settingsPage?.SetTheme(_palette, _fonts, _dpi, SettingsBounds());
        old.Dispose(); // Only once the pages hold the new fonts.
        Layout();
        (int width, int height) = WindowSize();
        PInvoke.SetWindowPos(Handle, default, suggested->left, suggested->top, width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        RedrawAll();
    }

    private void FocusFieldAt(int x, int y)
    {
        foreach (TextField field in _fields)
        {
            if (_editorPage is null && field.Page == _page && Contains(field.Frame, x, y) && PInvoke.IsWindowEnabled(field.Edit))
            {
                PInvoke.SetFocus(field.Edit);
                return;
            }
        }
    }

    private void RedrawAll()
    {
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        _titleBar?.Invalidate();
        foreach (OwnerButton button in _buttons)
        {
            PInvoke.InvalidateRect(button.Hwnd, (RECT*)null, false);
        }

        foreach (TextField field in _fields)
        {
            PInvoke.InvalidateRect(field.Edit, (RECT*)null, true);
        }
    }

    private void InvalidateField(TextField field)
    {
        RECT frame = field.Frame;
        PInvoke.InvalidateRect(Handle, &frame, false);
    }

    private void InvalidateStatus()
    {
        RECT status = _statusRect;
        PInvoke.InvalidateRect(Handle, &status, false);
    }

    private static bool Contains(RECT outer, RECT inner) =>
        inner.left >= outer.left && inner.top >= outer.top && inner.right <= outer.right && inner.bottom <= outer.bottom;

    private static bool Contains(RECT rect, int x, int y) =>
        x >= rect.left && x < rect.right && y >= rect.top && y < rect.bottom;

    private static string ButtonName(MouseButton button) => button switch
    {
        MouseButton.Right => Strings.ButtonRight,
        MouseButton.Middle => Strings.ButtonMiddle,
        _ => Strings.ButtonLeft,
    };

    private static string ClickTypeName(ClickType type) =>
        type == ClickType.Double ? Strings.ClickDouble : Strings.ClickSingle;

    private string ErrorText(FieldError error) => error.Error switch
    {
        FormError.IntervalTooShort => Strings.ErrorIntervalTooShort,
        FormError.IntervalTooLong => Strings.ErrorIntervalTooLong,
        FormError.JitterTooLarge => Strings.ErrorJitterTooLarge,
        FormError.RepeatCountTooSmall => Strings.ErrorRepeatCountTooSmall,
        _ => string.Format(CultureInfo.CurrentCulture, Strings.ErrorNotAWholeNumber,
            _fields.First(f => f.Field.Equals(error.Field)).Name),
    };

    /// <param name="Text">Read at each paint, so the message follows the language.</param>
    private sealed record Message(Func<string> Text, Tone Tone);
}
