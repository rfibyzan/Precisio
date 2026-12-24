using System.Globalization;
using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Macros.Editing;
using Precisio.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Editor;

/// <summary>
/// The macro editor, after "Editor Macro / Blok (ID)" in docs/design/Precisio-UI.figcraft: a toolbar, the step list,
/// and under it the settings of the selected step. A page inside the main window, below its title bar, in place of the
/// tabs. The main window owns the size, the title bar, the theme, the DPI, the fonts, and everything below the page.
/// What is edited is the <see cref="EditorSession"/>, which outlives the page.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe partial class EditorPage : Window
{
    private const string ClassName = "Precisio.EditorPage";

    // WS_EX_CONTROLPARENT lets the dialog manager of the main window Tab into the page's controls.
    private const WINDOW_STYLE Style = WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_CLIPCHILDREN;

    /// <summary>In front of the main button's label, for the eye only.</summary>
    private const string AddMark = "+  ";
    private static bool s_registered;

    private readonly IEditorHost _host;
    private readonly EditorSession _session;
    private readonly MacroEditor _editor;
    private readonly List<OwnerButton> _buttons = [];
    private StepListView _list = null!;
    private OwnerButton _add = null!;
    private OwnerButton _save = null!;
    private Palette _palette;
    private Fonts _fonts;
    private uint _dpi;

    /// <summary>Set once the page is going, so focus leaving a field meanwhile changes nothing.</summary>
    private bool _closing;

    private EditorPage(IEditorHost host, Palette palette, Fonts fonts, uint dpi)
    {
        _host = host;
        _session = host.Session;
        _editor = _session.Editor;
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
    }

    /// <summary>
    /// Creates the page at <paramref name="bounds"/> in <paramref name="parent"/>'s client area, on the host's session,
    /// and focuses the step list. The fonts stay the parent's: it hands new ones over with <see cref="SetTheme"/>.
    /// </summary>
    public static EditorPage Open(IEditorHost host, HWND parent, RECT bounds, Palette palette, Fonts fonts, uint dpi)
    {
        if (!s_registered)
        {
            RegisterClass(ClassName, ArrowCursor);
            StepListView.Register();
            KeyCaptureField.Register();
            s_registered = true;
        }

        var page = new EditorPage(host, palette, fonts, dpi);
        page.Create(ClassName, Strings.EditorTitle, Style, WINDOW_EX_STYLE.WS_EX_CONTROLPARENT,
            bounds.left, bounds.top, bounds.right - bounds.left, bounds.bottom - bounds.top, parent);
        page.Initialize();
        PInvoke.SetFocus(page._list.Handle);
        return page;
    }

    private void Initialize()
    {
        // Creation order is the Tab order.
        _add = AddButton(ButtonKind.Primary, () => AddMark + Strings.EditorAddStep, "Ins", () => Strings.EditorAddStep);
        _save = AddButton(ButtonKind.Secondary, () => Strings.MacroSave, "Ctrl+S");
        _list = StepListView.Create(Handle, _editor, LoadPanel, OpenRowMenu, DropSteps, OnListReleased, _palette, _fonts, _dpi);
        _list.EmptyHelp = EmptyHelp();
        CreatePanel();

        LoadForm();
        _panelOpen = _editor.Selected >= 0;
        Layout();
        PlaybackChanged();
    }

    /// <param name="label">
    /// Read now, and again when the language changes; <c>null</c> for a select, whose text is its value, and for a
    /// button that is only an icon.
    /// </param>
    /// <param name="accessibleName">The window text screen readers read, when it is not the label.</param>
    /// <param name="beside">See <see cref="OwnerButton.Beside"/>.</param>
    private OwnerButton AddButton(ButtonKind kind, Func<string>? label, string? hint = null,
        Func<string>? accessibleName = null, HWND beside = default)
    {
        int id = 200 + _buttons.Count;
        string text = label?.Invoke() ?? string.Empty;
        HWND hwnd = CreateChild("BUTTON", accessibleName?.Invoke() ?? text,
            WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)Native.BS_OWNERDRAW, Handle, id);
        var button = new OwnerButton(hwnd, id, kind, text)
        {
            Hint = hint, Label = label, AccessibleName = accessibleName, Beside = beside,
        };
        _buttons.Add(button);
        return button;
    }

    protected override LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case PInvoke.WM_ERASEBKGND:
                return (LRESULT)1;

            case PInvoke.WM_PAINT:
                Paint();
                return default;

            case PInvoke.WM_SETFOCUS when !_closing && _list is not null:
                // Windows hands a hidden control's focus to its parent; the page itself has no use for it.
                PInvoke.SetFocus(_list.Handle);
                return default;

            case PInvoke.WM_LBUTTONDOWN:
                // A click outside the key field cancels its capture, also where the click moves no focus.
                _keyCapture.CancelCapture();
                FocusFieldAt((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
                return default;

            case PInvoke.WM_DRAWITEM:
                var item = (DRAWITEMSTRUCT*)lParam.Value;
                if (_buttons.Find(b => b.Hwnd == item->hwndItem) is { } button)
                {
                    ButtonPainter.Draw(item, button, _palette, _fonts, _dpi);
                }

                return (LRESULT)1;

            case PInvoke.WM_COMMAND:
                OnCommand((int)(wParam.Value & 0xFFFF), (uint)((wParam.Value >> 16) & 0xFFFF));
                return default;

            case PInvoke.WM_CTLCOLORBTN:
                return ButtonPainter.EraseColor((HDC)(nint)wParam.Value, _buttons.Find(b => b.Hwnd == (HWND)lParam.Value)?.Kind, _palette);

            case PInvoke.WM_CTLCOLOREDIT:
            case PInvoke.WM_CTLCOLORSTATIC:
                return FieldPainter.ColorEdit((HDC)(nint)wParam.Value, enabled: message == PInvoke.WM_CTLCOLOREDIT, _palette);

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
                return default;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    /// <summary>Destroys the page. The macro, its history and the selection stay in the session.</summary>
    public void Close()
    {
        _closing = true;
        PInvoke.DestroyWindow(Handle);
        _session.Leave();
    }

    private string EmptyHelp() => _host.Hotkeys.Record is { } record
        ? string.Format(CultureInfo.CurrentCulture, Strings.EditorEmptyHelp, record)
        : Strings.EditorEmptyHelpNoHotkey;

    /// <summary>The hotkeys changed in Pengaturan: name the new ones in the help texts.</summary>
    public void HotkeysChanged()
    {
        _list.EmptyHelp = EmptyHelp();
        _list.Refresh();
        LayoutPanel();
    }

    /// <summary>
    /// Shows every text in the language Pengaturan just chose. The list, the selection and the undo history stay; the
    /// panel reads the selected step again, so durations take the language's decimal separator.
    /// </summary>
    public void ApplyLanguage()
    {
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
        foreach (OwnerButton select in new[] { _mouseButtonSelect, _clickActionSelect, _unitSelect, _positionSelect })
        {
            select.Text = string.Empty;
        }

        _list.EmptyHelp = EmptyHelp();
        _list.Refresh();
        LoadPanel();
        Layout();
        RedrawAll();
    }

    /// <summary>Takes the main window's theme, fonts, DPI, and the page's place in it.</summary>
    public void SetTheme(Palette palette, Fonts fonts, uint dpi, RECT bounds)
    {
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
        Place(Handle, bounds);
        _list.SetTheme(_palette, _fonts, _dpi);
        _keyCapture.SetTheme(_palette, _fonts, _dpi);
        Layout();
        RedrawAll();
    }

    private static string Format(string format, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, format, args);
}
