using Precisio.App.Resources;
using System.Globalization;
using Precisio.App.Ui;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;
using Precisio.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App;

/// <summary>
/// Pengaturan, after "Pengaturan (ID)" in docs/design/Precisio-UI.figcraft: hotkeys, theme, language, always on top
/// and minimize to tray. A page inside the main window, below its title bar, in place of the tabs; the main window
/// owns the title bar, the theme, the DPI and the fonts. Nothing changes until Simpan.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe class SettingsPage : Window
{
    private const string ClassName = "Precisio.SettingsPage";

    // WS_EX_CONTROLPARENT lets the dialog manager of the main window Tab into the page's controls.
    private const WINDOW_STYLE Style = WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_CLIPCHILDREN;

    private const int ClientWidth = 400;
    private const int Padding = 16;
    private const int ContentWidth = ClientWidth - 2 * Padding;
    private const int HotkeyFieldWidth = 160;
    private static bool s_registered;

    private static readonly ThemeChoice[] s_themes = [ThemeChoice.System, ThemeChoice.Light, ThemeChoice.Dark];

    private static readonly LanguageChoice[] s_languages =
        [LanguageChoice.System, LanguageChoice.Indonesian, LanguageChoice.English];

    private readonly HWND _parent;
    private readonly Action<SettingsChoice> _onSave;
    private readonly Action<HWND?> _setCapture;
    private readonly Action _heightChanged;
    private readonly Action _onClosed;
    private readonly bool _initialAlwaysOnTop;
    private readonly bool _initialMinimizeToTray;
    private readonly List<OwnerButton> _buttons = [];
    private readonly List<(string Text, RECT Rect, TextStyle Style)> _texts = [];
    private readonly Dictionary<HotkeyAction, HotkeyField> _hotkeyFields = [];
    private readonly Dictionary<HotkeyAction, (string Text, FieldTone Tone)> _hotkeyMessages = [];
    private HotkeyBindings _hotkeys;
    private OwnerButton[] _themeButtons = [];
    private OwnerButton _languageSelect = null!;
    private OwnerButton _alwaysOnTop = null!;
    private OwnerButton _minimizeToTray = null!;
    private OwnerButton _restore = null!;
    private OwnerButton _cancel = null!;
    private OwnerButton _save = null!;
    private Palette _palette;
    private Fonts _fonts;
    private uint _dpi;
    private ThemeChoice _theme;
    private LanguageChoice _language;
    private RECT _themeTrack;
    private RECT _separator;
    private RECT _hotkeySeparator;
    private RECT _footerLine;
    private bool _closing;

    private SettingsPage(HWND parent, SettingsChoice current, Palette palette, Fonts fonts, uint dpi,
        Action<SettingsChoice> onSave, Action<HWND?> setCapture, Action heightChanged, Action onClosed)
    {
        _parent = parent;
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
        _theme = current.Theme;
        _language = current.Language;
        _initialAlwaysOnTop = current.AlwaysOnTop;
        _initialMinimizeToTray = current.MinimizeToTray;
        _hotkeys = current.Hotkeys;
        _onSave = onSave;
        _setCapture = setCapture;
        _heightChanged = heightChanged;
        _onClosed = onClosed;
    }

    private enum TextStyle
    {
        Heading,
        Body,
        Label,
        Help,
        Error,
        Warning,
    }

    /// <summary>The page's height in physical pixels, from the first hotkey heading to below Simpan.</summary>
    public int PageHeight { get; private set; }

    /// <summary>
    /// Creates the page at <paramref name="top"/> in <paramref name="parent"/>'s client area and focuses the first
    /// hotkey field. The fonts stay the parent's: it hands new ones over with <see cref="SetTheme"/>.
    /// </summary>
    /// <param name="onSave">Simpan: apply and store the choices. The page closes first.</param>
    /// <param name="setCapture">Sends every key to a hotkey field while it captures; <c>null</c> ends that.</param>
    /// <param name="heightChanged">The page grew or shrank, after a hotkey message came or went.</param>
    /// <param name="onClosed">Runs before the page goes, so the parent can show its tabs again and keep the focus.</param>
    public static SettingsPage Open(HWND parent, int top, SettingsChoice current, Palette palette, Fonts fonts, uint dpi,
        Action<SettingsChoice> onSave, Action<HWND?> setCapture, Action heightChanged, Action onClosed)
    {
        if (!s_registered)
        {
            RegisterClass(ClassName, ArrowCursor);
            s_registered = true;
        }

        var page = new SettingsPage(parent, current, palette, fonts, dpi, onSave, setCapture, heightChanged, onClosed);
        page.Create(ClassName, Strings.TitleSettings, Style, WINDOW_EX_STYLE.WS_EX_CONTROLPARENT,
            0, top, Scale.By(ClientWidth, dpi), 0, parent);
        page.Initialize();
        PInvoke.SetFocus(page._hotkeyFields[HotkeyAction.StartStop].Hwnd);
        return page;
    }

    private void Initialize()
    {
        // Creation order is the Tab order. Each WS_GROUP starts a group the arrow keys move within.
        foreach (HotkeyAction action in HotkeyBindings.Actions)
        {
            HotkeyAction bound = action;
            _hotkeyFields[action] = HotkeyField.Create(Handle, 80 + (int)action, HotkeyName(action), _hotkeys[action],
                clearable: action != HotkeyAction.Emergency, chord => OnHotkeyChanged(bound, chord), _setCapture,
                _palette, _fonts, _dpi, WINDOW_STYLE.WS_GROUP);
        }

        _themeButtons =
        [
            AddButton(ButtonKind.Segment, Strings.ThemeSystem, WINDOW_STYLE.WS_GROUP, Strings.SettingsTheme),
            AddButton(ButtonKind.Segment, Strings.ThemeLight, 0, Strings.SettingsTheme),
            AddButton(ButtonKind.Segment, Strings.ThemeDark, 0, Strings.SettingsTheme),
        ];
        _languageSelect = AddButton(ButtonKind.Select, string.Empty, WINDOW_STYLE.WS_GROUP | WINDOW_STYLE.WS_TABSTOP);
        _ = new SegmentGroup(_themeButtons);
        _alwaysOnTop = AddButton(ButtonKind.Checkbox, Strings.AlwaysOnTop, WINDOW_STYLE.WS_GROUP | WINDOW_STYLE.WS_TABSTOP);
        _alwaysOnTop.Checked = _initialAlwaysOnTop;
        _minimizeToTray = AddButton(ButtonKind.Checkbox, Strings.MinimizeToTray, WINDOW_STYLE.WS_GROUP | WINDOW_STYLE.WS_TABSTOP);
        _minimizeToTray.Checked = _initialMinimizeToTray;
        _restore = AddButton(ButtonKind.Outline, Strings.SettingsRestoreDefaults, WINDOW_STYLE.WS_GROUP | WINDOW_STYLE.WS_TABSTOP);
        _cancel = AddButton(ButtonKind.Outline, Strings.Cancel, WINDOW_STYLE.WS_TABSTOP);
        _save = AddButton(ButtonKind.Primary, Strings.SettingsSave, WINDOW_STYLE.WS_TABSTOP);
        SyncTheme();
        SyncLanguage();
        CheckHotkeys();

        Layout();
    }

    private static string HotkeyName(HotkeyAction action) => action switch
    {
        HotkeyAction.StartStop => Strings.HotkeyStartStop,
        HotkeyAction.Record => Strings.HotkeyRecord,
        HotkeyAction.Play => Strings.HotkeyPlay,
        _ => Strings.HotkeyEmergency,
    };

    private void OnHotkeyChanged(HotkeyAction action, KeyChord? chord)
    {
        _hotkeys = _hotkeys.With(action, chord);
        CheckHotkeys();
        Layout();
        RedrawAll();
    }

    /// <summary>
    /// A clash with another Precisio hotkey is an error and blocks Simpan. A key people type with, or one another
    /// program registered, only gets a warning: Precisio takes it from them while it runs.
    /// </summary>
    private void CheckHotkeys()
    {
        _hotkeyMessages.Clear();
        foreach (HotkeyAction action in HotkeyBindings.Actions)
        {
            if (_hotkeys[action] is not { } chord)
            {
                continue;
            }

            if (_hotkeys.ConflictsOf(action) is [var other, ..])
            {
                _hotkeyMessages[action] = (Format(Strings.HotkeyConflict, HotkeyName(other)), FieldTone.Error);
            }
            else if (action != HotkeyAction.Emergency && HotkeyBindings.BlocksTyping(chord))
            {
                // The emergency stop is armed only while something runs, so it never gets in the way of typing.
                _hotkeyMessages[action] = (Format(Strings.HotkeyBlocksTyping, chord), FieldTone.Warning);
            }
            else if (HotkeyProbe.IsTakenElsewhere(Handle, chord))
            {
                _hotkeyMessages[action] = (Format(Strings.HotkeyShared, chord), FieldTone.Warning);
            }
        }

        foreach ((HotkeyAction action, HotkeyField field) in _hotkeyFields)
        {
            field.Tone = _hotkeyMessages.TryGetValue(action, out var message) ? message.Tone : FieldTone.Normal;
        }

        if (_save is not null)
        {
            PInvoke.EnableWindow(_save.Hwnd, _hotkeys.Conflicts().Count == 0);
        }
    }

    private static string Format(string format, object value) => string.Format(CultureInfo.CurrentCulture, format, value);

    /// <summary>
    /// The theme buttons notify when they get the focus (<c>BS_NOTIFY</c>), so the arrow keys choose as they move,
    /// as in a radio group; only the chosen one is a Tab stop.
    /// </summary>
    /// <param name="group">The label painted above the control, which screen readers hear before the text.</param>
    private OwnerButton AddButton(ButtonKind kind, string text, WINDOW_STYLE extra, string? group = null)
    {
        int id = 100 + _buttons.Count;
        var style = (WINDOW_STYLE)Native.BS_OWNERDRAW | extra;
        if (kind == ButtonKind.Segment)
        {
            style |= (WINDOW_STYLE)Native.BS_NOTIFY;
        }

        HWND hwnd = CreateChild("BUTTON", group is null ? text : group + ": " + text, style, Handle, id);
        var button = new OwnerButton(hwnd, id, kind, text);
        _buttons.Add(button);
        return button;
    }

    protected override LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case PInvoke.WM_LBUTTONDOWN:
                // A click outside the field cancels its capture, also where the click moves no focus.
                CancelCapture();
                break;

            case PInvoke.WM_ERASEBKGND:
                return (LRESULT)1;

            case PInvoke.WM_PAINT:
                Paint();
                return default;

            case PInvoke.WM_DRAWITEM:
                var item = (DRAWITEMSTRUCT*)lParam.Value;
                if (_buttons.Find(b => b.Hwnd == item->hwndItem) is { } button)
                {
                    ButtonPainter.Draw(item, button, _palette, _fonts, _dpi);
                }

                return (LRESULT)1;

            case PInvoke.WM_CTLCOLORBTN:
                return ButtonPainter.EraseColor((HDC)(nint)wParam.Value, _buttons.Find(b => b.Hwnd == (HWND)lParam.Value)?.Kind, _palette);

            case PInvoke.WM_COMMAND:
                int id = (int)(wParam.Value & 0xFFFF);
                uint notification = (uint)((wParam.Value >> 16) & 0xFFFF);
                OnCommand(id, notification);
                return default;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    /// <summary>
    /// Enter, which the dialog manager sends to the main window as IDOK: owner-drawn buttons are not push buttons
    /// to it. Presses the focused button, and Simpan otherwise. Esc does nothing here: it may be a hotkey.
    /// </summary>
    public void PressEnter()
    {
        HWND focus = PInvoke.GetFocus();
        if (_buttons.Exists(b => b.Hwnd == focus) && focus != _save.Hwnd)
        {
            PInvoke.SendMessage(focus, Native.BM_CLICK, 0, 0);
        }
        else
        {
            Save();
        }
    }

    /// <summary>Ends a hotkey field's capture, as a click outside it does.</summary>
    public void CancelCapture()
    {
        foreach (HotkeyField field in _hotkeyFields.Values)
        {
            field.CancelCapture();
        }
    }

    /// <summary>Takes the main window's theme, fonts and DPI, and moves below its title bar.</summary>
    public void SetTheme(Palette palette, Fonts fonts, uint dpi, int top)
    {
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
        foreach (HotkeyField field in _hotkeyFields.Values)
        {
            field.SetTheme(_palette, _fonts, _dpi);
        }

        PInvoke.SetWindowPos(Handle, default, 0, top, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        // No height callback: the main window lays itself out next, and on a DPI change it must size itself once,
        // to the rectangle Windows suggests, not first at its old place.
        Layout(notify: false);
        RedrawAll();
    }

    private void OnCommand(int id, uint notification)
    {
        if (_buttons.Find(b => b.Id == id) is not { } button)
        {
            return;
        }

        int themeIndex = Array.IndexOf(_themeButtons, button);
        if (themeIndex >= 0 && notification is Native.BN_CLICKED or Native.BN_SETFOCUS)
        {
            _theme = s_themes[themeIndex];
            SyncTheme();
            return;
        }

        if (notification != Native.BN_CLICKED)
        {
            return;
        }

        if (button == _languageSelect)
        {
            // A plain array, not LINQ over the enum: that alone costs Native AOT some 30 KB of generic code.
            var names = new string?[s_languages.Length];
            var chosen = new bool[s_languages.Length];
            for (int i = 0; i < s_languages.Length; i++)
            {
                names[i] = LanguageName(s_languages[i]);
                chosen[i] = s_languages[i] == _language;
            }

            // The main window already waits (its modal depth is up), so the menu needs no more than its own loop.
            int index = PopupChoice.ChooseIndex(_parent, _languageSelect.Hwnd, names, chosen, _palette, _fonts, show => show());
            if (index >= 0)
            {
                _language = s_languages[index];
                SyncLanguage();
            }
        }
        else if (button == _alwaysOnTop || button == _minimizeToTray)
        {
            button.Checked = !button.Checked;
        }
        else if (button == _restore)
        {
            _theme = AppSettings.Default.Theme;
            _language = AppSettings.Default.Language;
            _alwaysOnTop.Checked = AppSettings.Default.AlwaysOnTop;
            _minimizeToTray.Checked = AppSettings.Default.MinimizeToTray;
            _hotkeys = AppSettings.Default.Hotkeys;
            foreach ((HotkeyAction action, HotkeyField field) in _hotkeyFields)
            {
                field.Chord = _hotkeys[action];
            }

            SyncTheme();
            SyncLanguage();
            CheckHotkeys();
            Layout();
            RedrawAll();
        }
        else if (button == _cancel)
        {
            Close();
        }
        else if (button == _save)
        {
            Save();
        }
    }

    private void Save()
    {
        if (_hotkeys.Conflicts().Count > 0)
        {
            return; // Enter in a field while Simpan is disabled.
        }

        var choice = new SettingsChoice(_theme, _language, _alwaysOnTop.Checked, _minimizeToTray.Checked, _hotkeys);
        Close();
        _onSave(choice);
    }

    /// <summary>Closes the page as Batal does.</summary>
    public void Cancel() => Close();

    private void Close()
    {
        if (_closing)
        {
            return;
        }

        // The parent takes the focus before the page goes, so it never falls to nothing.
        _closing = true;
        _onClosed();
        PInvoke.DestroyWindow(Handle);
    }

    private OwnerButton ThemeButton(ThemeChoice theme) => _themeButtons[Array.IndexOf(s_themes, theme)];

    private void SyncTheme()
    {
        foreach (OwnerButton button in _themeButtons)
        {
            bool chosen = button == ThemeButton(_theme);
            button.Checked = chosen;
            nint style = PInvoke.GetWindowLongPtr(button.Hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
            style = chosen ? style | (nint)WINDOW_STYLE.WS_TABSTOP : style & ~(nint)WINDOW_STYLE.WS_TABSTOP;
            PInvoke.SetWindowLongPtr(button.Hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE, style);
        }
    }

    /// <summary>Ikuti Windows names the language it gives now; each language is named in itself.</summary>
    private static string LanguageName(LanguageChoice language) => language switch
    {
        LanguageChoice.Indonesian => Strings.LanguageIndonesian,
        LanguageChoice.English => Strings.LanguageEnglish,
        _ => Format(Strings.LanguageSystem, Localization.WindowsLanguage == AppLanguage.Indonesian
            ? Strings.LanguageIndonesian
            : Strings.LanguageEnglish),
    };

    /// <summary>The select paints the choice; its window text, which screen readers read, also names the field.</summary>
    private void SyncLanguage()
    {
        _languageSelect.Text = LanguageName(_language);
        PInvoke.SetWindowText(_languageSelect.Hwnd, Strings.SettingsLanguage + ": " + _languageSelect.Text);
        PInvoke.InvalidateRect(_languageSelect.Hwnd, (RECT*)null, false);
    }

    private int S(int pixels) => Scale.By(pixels, _dpi);

    private void Layout(bool notify = true)
    {
        int oldHeight = PageHeight;
        HDC measureDc = PInvoke.CreateCompatibleDC(default);
        var measure = new Canvas(measureDc);
        try
        {
            LayoutWith(ref measure);
        }
        finally
        {
            measure.Dispose();
            PInvoke.DeleteDC(measureDc);
        }

        PInvoke.SetWindowPos(Handle, default, 0, 0, S(ClientWidth), PageHeight,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        if (notify && oldHeight != 0 && oldHeight != PageHeight)
        {
            _heightChanged();
        }
    }

    private void LayoutWith(ref Canvas measure)
    {
        _texts.Clear();
        int left = S(Padding);
        int width = S(ContentWidth);
        int y = S(16);

        // Hotkey
        _texts.Add((Strings.SettingsHotkeys, Rect(left, y, width, S(20)), TextStyle.Heading));
        y += S(20) + S(10);
        int fieldWidth = S(HotkeyFieldWidth);
        foreach (HotkeyAction action in HotkeyBindings.Actions)
        {
            _texts.Add((HotkeyName(action), Rect(left, y + S(8), width - fieldWidth - S(12), S(20)), TextStyle.Body));
            Place(_hotkeyFields[action].Hwnd, Rect(left + width - fieldWidth, y, fieldWidth, S(36)));
            y += S(36);
            if (_hotkeyMessages.TryGetValue(action, out var message))
            {
                int height = measure.MeasureHeight(message.Text, _fonts.Small, width);
                _texts.Add((message.Text, Rect(left, y + S(6), width, height),
                    message.Tone == FieldTone.Error ? TextStyle.Error : TextStyle.Warning));
                y += S(6) + height;
            }

            y += S(10);
        }

        int helpHeight = measure.MeasureHeight(Strings.HotkeyHelp, _fonts.Small, width);
        _texts.Add((Strings.HotkeyHelp, Rect(left, y, width, helpHeight), TextStyle.Help));
        y += helpHeight + S(20);
        _hotkeySeparator = Rect(left, y, width, Math.Max(1, S(1)));
        y += S(1) + S(20);

        // Tampilan
        _texts.Add((Strings.SettingsAppearance, Rect(left, y, width, S(20)), TextStyle.Heading));
        y += S(20) + S(12);
        _texts.Add((Strings.SettingsTheme, Rect(left, y, width, S(16)), TextStyle.Label));
        y += S(16) + S(6);
        _themeTrack = Rect(left, y, width, S(36));
        int segment = (width - S(6)) / _themeButtons.Length;
        for (int i = 0; i < _themeButtons.Length; i++)
        {
            Place(_themeButtons[i].Hwnd, Rect(left + S(3) + i * segment, y + S(3), segment, S(30)));
        }

        y += S(36) + S(16);
        _texts.Add((Strings.SettingsLanguage, Rect(left, y, width, S(16)), TextStyle.Label));
        y += S(16) + S(6);
        Place(_languageSelect.Hwnd, Rect(left, y, width, S(36)));
        y += S(36) + S(20);
        _separator = Rect(left, y, width, Math.Max(1, S(1)));
        y += S(1) + S(20);

        // Umum
        _texts.Add((Strings.SettingsGeneral, Rect(left, y, width, S(20)), TextStyle.Heading));
        y += S(20) + S(12);
        foreach (OwnerButton checkbox in new[] { _alwaysOnTop, _minimizeToTray })
        {
            int checkboxWidth = S(24) + measure.MeasureWidth(checkbox.Text, _fonts.Body) + S(4);
            Place(checkbox.Hwnd, Rect(left, y - S(2), checkboxWidth, S(24)));
            y += S(20) + S(12);
        }

        y += S(8);

        // Footer
        _footerLine = Rect(0, y, S(ClientWidth), Math.Max(1, S(1)));
        int buttonTop = y + S(1) + S(12);
        int restoreWidth = ButtonPainter.Width(ref measure, _restore, _fonts, _dpi);
        int cancelWidth = ButtonPainter.Width(ref measure, _cancel, _fonts, _dpi);
        int saveWidth = ButtonPainter.Width(ref measure, _save, _fonts, _dpi);
        int right = left + width;
        Place(_restore.Hwnd, Rect(left, buttonTop, restoreWidth, S(36)));
        Place(_save.Hwnd, Rect(right - saveWidth, buttonTop, saveWidth, S(36)));
        Place(_cancel.Hwnd, Rect(right - saveWidth - S(8) - cancelWidth, buttonTop, cancelWidth, S(36)));
        PageHeight = y + S(64);
    }

    private void Paint()
    {
        HDC target = PInvoke.BeginPaint(Handle, out PAINTSTRUCT paint);
        PInvoke.GetClientRect(Handle, out RECT client);
        int width = client.right;
        int height = client.bottom;
        HDC dc = PInvoke.CreateCompatibleDC(target);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(target, width, height);
        HGDIOBJ oldBitmap = PInvoke.SelectObject(dc, bitmap);
        var canvas = new Canvas(dc);
        try
        {
            Palette p = _palette;
            canvas.Fill(client, p.Background);
            canvas.FillRounded(_themeTrack, S(8), p.Muted);
            foreach ((string text, RECT rect, TextStyle style) in _texts)
            {
                (HFONT font, Rgb color) = style switch
                {
                    TextStyle.Heading => (_fonts.BodyStrong, p.Foreground),
                    TextStyle.Body => (_fonts.Body, p.Foreground),
                    TextStyle.Error => (_fonts.Small, p.DestructiveText),
                    TextStyle.Warning => (_fonts.Small, p.Warning),
                    _ => (_fonts.Small, p.MutedForeground),
                };
                canvas.Text(text, rect, font, color, DRAW_TEXT_FORMAT.DT_WORDBREAK | DRAW_TEXT_FORMAT.DT_NOPREFIX);
            }

            canvas.Fill(_hotkeySeparator, p.Border);
            canvas.Fill(_separator, p.Border);
            canvas.Fill(_footerLine, p.Border);
        }
        finally
        {
            canvas.Dispose();
        }

        PInvoke.BitBlt(target, 0, 0, width, height, dc, 0, 0, ROP_CODE.SRCCOPY);
        PInvoke.SelectObject(dc, oldBitmap);
        PInvoke.DeleteObject(bitmap);
        PInvoke.DeleteDC(dc);
        PInvoke.EndPaint(Handle, &paint);
    }

    private void RedrawAll()
    {
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        foreach (OwnerButton button in _buttons)
        {
            PInvoke.InvalidateRect(button.Hwnd, (RECT*)null, false);
        }

        foreach (HotkeyField field in _hotkeyFields.Values)
        {
            PInvoke.InvalidateRect(field.Hwnd, (RECT*)null, false);
        }
    }

    private static void Place(HWND hwnd, RECT rect) =>
        PInvoke.SetWindowPos(hwnd, default, rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    private static RECT Rect(int x, int y, int width, int height) =>
        new() { left = x, top = y, right = x + width, bottom = y + height };
}
