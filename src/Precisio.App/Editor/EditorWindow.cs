using System.Globalization;
using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Hotkeys;
using Precisio.Core.Macros.Editing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Editor;

/// <summary>
/// The macro editor: a toolbar, the step list and an inspector, after "Editor Macro / Blok (ID)". It edits the
/// Macro tab's document; <see cref="IEditorHost"/> saves it and keeps the tab up to date.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe partial class EditorWindow : Window
{
    private const string ClassName = "Precisio.Editor";
    private const WINDOW_STYLE Style = WINDOW_STYLE.WS_OVERLAPPEDWINDOW | WINDOW_STYLE.WS_CLIPCHILDREN;
    private const int IdOk = 1;
    private const int IdCancel = 2;
    private static bool s_registered;

    private readonly IEditorHost _host;
    private readonly List<OwnerButton> _buttons = [];
    private MacroEditor _editor = null!;
    private StepListView _list = null!;
    private OwnerButton _add = null!;
    private OwnerButton _record = null!;
    private OwnerButton _duplicate = null!;
    private OwnerButton _delete = null!;
    private OwnerButton _save = null!;
    private OwnerButton _testPlay = null!;
    private Palette _palette = AppTheme.Palette;
    private Fonts _fonts = null!;
    private uint _dpi;

    /// <summary>Created in <see cref="Initialize"/>; messages sent while the window is being created find it null.</summary>
    private TitleBar? _titleBar;

    private EditorWindow(IEditorHost host, uint dpi)
    {
        _host = host;
        _dpi = dpi;
    }

    /// <summary>The open editor, for the message loop; <c>null</c> when none is open.</summary>
    public static EditorWindow? Current { get; private set; }

    /// <summary>Opens the editor on the host's document, or brings the open one to the front.</summary>
    public static EditorWindow Open(HWND owner, IEditorHost host)
    {
        if (Current is { } open)
        {
            open.Activate();
            return open;
        }

        if (!s_registered)
        {
            RegisterClass(ClassName, ArrowCursor);
            StepListView.Register();
            KeyCaptureField.Register();
            s_registered = true;
        }

        uint dpi = PInvoke.GetDpiForWindow(owner);
        var editor = new EditorWindow(host, dpi);
        (int width, int height) = editor.MinimumSize();
        editor.Create(ClassName, Strings.EditorTitle, Style, default,
            PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, width, height, owner);
        Current = editor;
        editor.Initialize();
        PInvoke.ShowWindow(editor.Handle, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
        PInvoke.SetFocus(editor._list.Handle);
        return editor;
    }

    public void Activate()
    {
        // The editor has no taskbar button, so this is the only way back once it is minimized; SW_SHOW would
        // leave it minimized.
        PInvoke.ShowWindow(Handle, PInvoke.IsIconic(Handle) ? SHOW_WINDOW_CMD.SW_RESTORE : SHOW_WINDOW_CMD.SW_SHOW);
        PInvoke.SetForegroundWindow(Handle);
    }

    private void Initialize()
    {
        _dpi = PInvoke.GetDpiForWindow(Handle);
        _fonts = new Fonts(_dpi);
        WindowTheme.ApplyTitleBar(Handle, _palette);
        _original = _host.Document.Macro;
        _originalDirty = _host.Document.IsDirty;
        _editor = new MacroEditor(_original.Steps);

        // Creation order is the Tab order.
        _titleBar = new TitleBar(Handle, TitleButtons.Minimize | TitleButtons.Close, resizable: true, firstId: 50, _ => { });
        _titleBar.ApplyFrame();
        _add = AddButton(ButtonKind.Primary, () => Strings.EditorAddStep, null);
        _record = AddButton(ButtonKind.Outline, () => _host.IsRecording ? Strings.Stop : Strings.EditorRecordHere,
            _host.Hotkeys.Record?.ToString());
        _list = StepListView.Create(Handle, _editor, OnSelectionChanged, OpenRowMenu, DropSteps, _palette, _fonts, _dpi);
        _list.EmptyHelp = EmptyHelp();
        CreatePanel();
        _duplicate = AddButton(ButtonKind.Outline, () => Strings.EditorDuplicate, "Ctrl+D");
        _delete = AddButton(ButtonKind.Ghost, () => Strings.EditorDelete, "Del");
        _delete.Danger = true;
        _testPlay = AddButton(ButtonKind.Outline, () => _host.IsPlaying ? Strings.Stop : Strings.EditorTestPlay,
            _host.Hotkeys.Play?.ToString());
        _save = AddButton(ButtonKind.Secondary, () => Strings.MacroSave, "Ctrl+S");

        UpdateTitle();
        LoadForm();
        Layout();
        if (_host.IsPlaying)
        {
            PlaybackChanged();
        }

        if (_host.IsRecording)
        {
            RecordingChanged();
        }
    }

    /// <param name="label">Read now, and again when the language changes; <c>null</c> for a select, whose text is
    /// its value.</param>
    /// <param name="accessibleName">The window text screen readers read, when it is not the label.</param>
    private OwnerButton AddButton(ButtonKind kind, Func<string>? label, string? hint, Func<string>? accessibleName = null)
    {
        int id = 200 + _buttons.Count;
        string text = label?.Invoke() ?? string.Empty;
        HWND hwnd = CreateChild("BUTTON", accessibleName?.Invoke() ?? text,
            WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)Native.BS_OWNERDRAW, Handle, id);
        var button = new OwnerButton(hwnd, id, kind, text) { Hint = hint, Label = label, AccessibleName = accessibleName };
        _buttons.Add(button);
        return button;
    }

    protected override LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        if (_titleBar is not null && _titleBar.TryHandleMessage(message, wParam, lParam, out LRESULT handled))
        {
            return handled;
        }

        switch (message)
        {
            case PInvoke.WM_ERASEBKGND:
                return (LRESULT)1;

            case PInvoke.WM_PAINT:
                Paint();
                return default;

            case PInvoke.WM_DRAWITEM:
                if (_titleBar?.TryDrawItem((DRAWITEMSTRUCT*)lParam.Value, _palette, _fonts, _dpi) == true)
                {
                    return (LRESULT)1;
                }

                if (_buttons.Find(b => b.Hwnd == ((DRAWITEMSTRUCT*)lParam.Value)->hwndItem) is { } button)
                {
                    ButtonPainter.Draw((DRAWITEMSTRUCT*)lParam.Value, button, _palette, _fonts, _dpi);
                }

                return (LRESULT)1;

            case PInvoke.WM_COMMAND:
                if (_titleBar?.TryCommand((int)(wParam.Value & 0xFFFF), (uint)((wParam.Value >> 16) & 0xFFFF)) != true)
                {
                    OnCommand((int)(wParam.Value & 0xFFFF), (uint)((wParam.Value >> 16) & 0xFFFF));
                }

                return default;

            case PInvoke.WM_CTLCOLORBTN:
                return ButtonPainter.EraseColor((HDC)(nint)wParam.Value, _buttons.Find(b => b.Hwnd == (HWND)lParam.Value)?.Kind, _palette);

            case PInvoke.WM_CTLCOLOREDIT:
            case PInvoke.WM_CTLCOLORSTATIC:
                return FieldPainter.ColorEdit((HDC)(nint)wParam.Value, enabled: message == PInvoke.WM_CTLCOLOREDIT, _palette);

            case PInvoke.WM_GETMINMAXINFO:
                (int minWidth, int minHeight) = MinimumSize();
                ((MINMAXINFO*)lParam.Value)->ptMinTrackSize = new System.Drawing.Point(minWidth, minHeight);
                return default;

            case PInvoke.WM_SIZE when _save is not null:
                Layout();
                return default;

            case PInvoke.WM_SETTINGCHANGE when WindowTheme.IsColorSchemeChange(lParam):
                ApplyTheme();
                return default;

            case PInvoke.WM_DPICHANGED:
                OnDpiChanged((uint)((wParam.Value >> 16) & 0xFFFF), (RECT*)lParam.Value);
                return default;

            case PInvoke.WM_CLOSE:
                Close();
                return default;

            case PInvoke.WM_TIMER when wParam.Value == PlaybackTimer:
                _list.SetPlaying(_host.PlaybackPosition?.Path);
                return default;

            case PInvoke.WM_TIMER when wParam.Value == CollectTimer:
                PInvoke.KillTimer(Handle, CollectTimer);
                ReturnMemory();
                return default;

            case PInvoke.WM_DESTROY:
                PInvoke.KillTimer(Handle, CollectTimer);
                PInvoke.KillTimer(Handle, PlaybackTimer);
                Current = null;
                _host.EditorClosed();
                return default;

            case PInvoke.WM_NCDESTROY:
                _fonts?.Dispose();
                break;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    private string EmptyHelp() => _host.Hotkeys.Record is { } record
        ? string.Format(CultureInfo.CurrentCulture, Strings.EditorEmptyHelp, record)
        : Strings.EditorEmptyHelpNoHotkey;

    /// <summary>The hotkeys changed in Pengaturan: show the new ones on the buttons.</summary>
    public void HotkeysChanged()
    {
        _record.Hint = _host.Hotkeys.Record?.ToString();
        _testPlay.Hint = _host.Hotkeys.Play?.ToString();
        _list.EmptyHelp = EmptyHelp();
        Layout();
        RedrawAll();
    }

    /// <summary>
    /// Shows every text in the language Pengaturan just chose. The list, the selection and the undo history stay; the
    /// panel reads the selected step again, so durations take the language's decimal separator.
    /// </summary>
    public void ApplyLanguage()
    {
        _titleBar!.Relabel();
        UpdateTitle();
        foreach (OwnerButton button in _buttons)
        {
            button.Relabel();
        }

        foreach (TextField field in _fields)
        {
            field.Relabel();
        }

        _keyCapture.Relabel();

        // A select's text is its value; emptying it makes the panel write value and name again.
        foreach (OwnerButton select in new[] { _mouseButtonSelect, _clickActionSelect, _unitSelect })
        {
            select.Text = string.Empty;
        }

        _list.EmptyHelp = EmptyHelp();
        _list.Refresh();
        LoadInspector();
        Layout();
        RedrawAll();
    }

    /// <summary>Repaints with <see cref="AppTheme.Palette"/>, after Windows or Pengaturan changed the theme.</summary>
    public void ApplyTheme()
    {
        _palette = AppTheme.Palette;
        WindowTheme.ApplyTitleBar(Handle, _palette);
        _list.SetTheme(_palette, _fonts, _dpi);
        _keyCapture.SetTheme(_palette, _fonts, _dpi);
        RedrawAll();
    }

    private void OnSelectionChanged() => LoadInspector();

    private void UpdateTitle()
    {
        var document = _host.Document;
        string detail = document.FileName ?? Strings.MacroUntitled;
        if (document.IsDirty || document.Path is null)
        {
            detail += " • " + Strings.EditorUnsaved;
        }

        PInvoke.SetWindowText(Handle, Strings.EditorTitle + " · " + detail);
        _titleBar!.Title = Strings.EditorTitle;
        _titleBar.Detail = detail;
        _titleBar.Invalidate();
    }

    private void OnDpiChanged(uint dpi, RECT* suggested)
    {
        _dpi = dpi;
        Fonts old = _fonts;
        _fonts = new Fonts(dpi);
        _list.SetTheme(_palette, _fonts, _dpi);
        _keyCapture.SetTheme(_palette, _fonts, _dpi);
        PInvoke.SetWindowPos(Handle, default, suggested->left, suggested->top,
            suggested->right - suggested->left, suggested->bottom - suggested->top,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Layout();

        // Disposed only now: until Layout the fields still use the old font.
        old.Dispose();
    }

    private static string Format(string format, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, format, args);
}
