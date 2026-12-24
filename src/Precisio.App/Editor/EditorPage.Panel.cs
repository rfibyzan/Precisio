using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Clicking;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using Precisio.Core.Settings;
using Precisio.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Editor;

/// <summary>
/// The settings of the selected step, under the list while something is selected. Every control is created once and
/// shown or hidden per step kind, so moving through the list does not flicker and the Tab order stays put. What goes
/// where comes from <see cref="StepPanelLayout"/>.
/// </summary>
internal sealed unsafe partial class EditorPage
{
    private const int FirstFieldId = 300;
    private const int KeyCaptureId = 390;
    private const int StaticId = 0xFFFF;
    private const int TrackInset = 3;

    /// <summary>The least room a segment's label needs around it, left and right together.</summary>
    private const int SegmentSpace = 24;
    private const int HeaderButtonPadding = 8;
    private const uint ES_MULTILINE = 0x0004;
    private const uint ES_AUTOVSCROLL = 0x0040;
    private const uint ES_WANTRETURN = 0x1000;
    private const uint DLGC_WANTTAB = 0x0002;
    private const uint DLGC_WANTALLKEYS = 0x0004;

    private readonly List<TextField> _fields = [];

    /// <summary>Every control the panel shows or hides, in creation (Tab) order.</summary>
    private readonly List<HWND> _panelControls = [];
    private readonly HashSet<HWND> _hidden = [];
    private readonly List<PanelText> _panelTexts = [];
    private readonly List<RECT> _tracks = [];
    private string _title = "";
    private RECT _titleRect;

    /// <summary>Whether the panel shows. It follows the selection, but waits for a mouse button held in the list.</summary>
    private bool _panelOpen;

    /// <summary>The selected step as the panel shows it, or <c>null</c> for no step, several, or a block end.</summary>
    private StepForm? _form;

    /// <summary>Set while the panel writes values into its fields, so their change notifications are ignored.</summary>
    private bool _loading;

    /// <summary>The text field's contents as loaded (with CR LF), to tell an edit from a line-ending difference.</summary>
    private string _shownText = "";

    private OwnerButton[] _holdSegments = [];
    private OwnerButton[] _repeatSegments = [];
    private OwnerButton[] _directionSegments = [];
    private KeyCaptureField _keyCapture = null!;
    private OwnerButton _keyList = null!;
    private OwnerButton _mouseButtonSelect = null!;
    private OwnerButton[] _keyActionSegments = [];
    private OwnerButton _clickActionSelect = null!;
    private TextField _ticks = null!;
    private TextField _repeatCount = null!;
    private TextField _duration = null!;
    private OwnerButton _unitSelect = null!;
    private OwnerButton _positionSelect = null!;
    private TextField _x = null!;
    private TextField _y = null!;
    private OwnerButton _pick = null!;
    private TextField _text = null!;
    private OwnerButton _duplicate = null!;
    private OwnerButton _delete = null!;
    private OwnerButton _dismiss = null!;

    private enum PanelTextStyle
    {
        /// <summary>One line, cut with an ellipsis.</summary>
        Line,

        /// <summary>One line at the right edge.</summary>
        Right,
        Wrapped,
    }

    /// <summary>What is wrong with the panel's fields, or <c>null</c>: the main window's status row shows it.</summary>
    public string? Error { get; private set; }

    private static char DecimalSeparator => StepText.Units.DecimalSeparator;

    /// <summary>Creates the panel's controls in the order of <see cref="PanelField"/>, which is the Tab order.</summary>
    private void CreatePanel()
    {
        _holdSegments = AddSegments(() => Strings.InspectorHold, () => Strings.InspectorHoldKeys, () => Strings.InspectorHoldByMouse);
        _repeatSegments = AddSegments(() => Strings.InspectorRepeat,
            () => Strings.InspectorRepeatCount, () => Strings.InspectorRepeatForever);
        _directionSegments = AddSegments(() => Strings.InspectorDirection, () => Strings.InspectorScrollUp,
            () => Strings.InspectorScrollDown, () => Strings.InspectorScrollLeft, () => Strings.InspectorScrollRight);
        _keyCapture = KeyCaptureField.Create(Handle, KeyCaptureId, () => Strings.KeyCaptureLabel, OnChordCaptured,
            _palette, _fonts, _dpi);
        _panelControls.Add(_keyCapture.Hwnd);
        _keyList = AddPanelButton(ButtonKind.KeyList, label: null, () => Strings.KeyCaptureList, _keyCapture.Hwnd);
        _keyCapture.ListButton = _keyList.Hwnd;
        _mouseButtonSelect = AddPanelButton(ButtonKind.Select, label: null);
        _keyActionSegments = AddSegments(() => Strings.InspectorAction,
            () => Strings.InspectorKeyPress, () => Strings.InspectorActionHold, () => Strings.InspectorKeyDown, () => Strings.InspectorKeyUp);
        _clickActionSelect = AddPanelButton(ButtonKind.Select, label: null);
        _ticks = AddPanelField(StepField.Ticks, () => Strings.InspectorTicks, 3, digitsOnly: true);
        _repeatCount = AddPanelField(StepField.RepeatCount, () => Strings.InspectorRounds, 7, suffix: () => Strings.SuffixTimes,
            digitsOnly: true);
        _duration = AddPanelField(StepField.Duration, () => Strings.InspectorDuration, 24);
        _unitSelect = AddPanelButton(ButtonKind.Select, label: null);
        _positionSelect = AddPanelButton(ButtonKind.Select, label: null);
        _x = AddPanelField(StepField.X, () => Strings.InspectorX, 11, prefix: Strings.InspectorX);
        _y = AddPanelField(StepField.Y, () => Strings.InspectorY, 11, prefix: Strings.InspectorY);
        _pick = AddPanelButton(ButtonKind.Outline,
            () => _form?.Kind == StepKind.Move ? Strings.InspectorPick : Strings.Pick, () => Strings.InspectorPick);
        _text = AddPanelField(StepField.Text, () => Strings.InspectorText, TypeTextStep.MaxLength, multiline: true);
        _duplicate = AddPanelButton(ButtonKind.Ghost, () => Strings.EditorDuplicate);
        _delete = AddPanelButton(ButtonKind.Ghost, () => Strings.EditorDelete);
        _delete.Danger = true;
        _dismiss = AddPanelButton(ButtonKind.Dismiss, label: null, () => Strings.EditorClosePanel);
    }

    private OwnerButton AddPanelButton(ButtonKind kind, Func<string>? label, Func<string>? accessibleName = null,
        HWND beside = default)
    {
        OwnerButton button = AddButton(kind, label, hint: null, accessibleName, beside);
        _panelControls.Add(button.Hwnd);
        return button;
    }

    /// <summary>A segmented choice; each segment's window text carries the label for screen readers.</summary>
    private OwnerButton[] AddSegments(Func<string> label, params Func<string>[] texts)
    {
        var segments = new OwnerButton[texts.Length];
        for (int i = 0; i < texts.Length; i++)
        {
            Func<string> text = texts[i];
            segments[i] = AddPanelButton(ButtonKind.Segment, text, () => label() + ": " + text());
        }

        _ = new SegmentGroup(segments);
        return segments;
    }

    private TextField AddPanelField(StepField field, Func<string> label, int limit, string? prefix = null,
        Func<string>? suffix = null, bool digitsOnly = false, bool multiline = false)
    {
        // A STATIC right before the EDIT is where screen readers take the field's name from; it is never seen.
        HWND name = CreateChild("STATIC", string.Empty, default, Handle, StaticId);

        int id = FirstFieldId + _fields.Count;
        WINDOW_STYLE style = WINDOW_STYLE.WS_TABSTOP | (multiline
            ? (WINDOW_STYLE)(ES_MULTILINE | ES_AUTOVSCROLL | ES_WANTRETURN) | WINDOW_STYLE.WS_VSCROLL
            : (WINDOW_STYLE)Native.ES_AUTOHSCROLL);
        if (digitsOnly)
        {
            style |= (WINDOW_STYLE)Native.ES_NUMBER;
        }

        HWND edit = CreateChild("EDIT", string.Empty, style, Handle, id);
        PInvoke.SendMessage(edit, Native.EM_SETLIMITTEXT, (nuint)limit, 0);
        if (multiline)
        {
            PInvoke.SetWindowSubclass(edit, &MultilineProcedure, 0, 0);
        }

        var textField = new TextField(edit, id, field, label, suffix) { Prefix = prefix, NameLabel = name, Compact = true };
        textField.Relabel();
        _fields.Add(textField);
        _panelControls.Add(edit);
        return textField;
    }

    /// <summary>
    /// A multi-line EDIT asks for every key. Tab goes back to the dialog manager so the keyboard is never trapped,
    /// and Esc too: in a dialog a multi-line EDIT answers Esc by closing its parent, here the page.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT MultilineProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        LRESULT result = PInvoke.DefSubclassProc(hwnd, message, wParam, lParam);
        if (message == PInvoke.WM_GETDLGCODE && lParam.Value != 0
            && ((MSG*)lParam.Value)->message == PInvoke.WM_KEYDOWN && ((MSG*)lParam.Value)->wParam.Value is 0x09 or 0x1B)
        {
            result = (LRESULT)(result.Value & ~(nint)(DLGC_WANTALLKEYS | DLGC_WANTTAB));
        }
        else if (message == PInvoke.WM_NCDESTROY)
        {
            PInvoke.RemoveWindowSubclass(hwnd, &MultilineProcedure, id);
        }

        return result;
    }

    /// <summary>
    /// The selection or the selected step is different now: opens, fills or closes the panel. Text that was not valid is
    /// dropped.
    /// </summary>
    private void LoadPanel()
    {
        if (_closing)
        {
            return;
        }

        LoadForm();
        bool open = _editor.Selected >= 0;
        if (open && !_panelOpen && _list.IsPressed)
        {
            return; // OnListReleased opens it.
        }

        if (open == _panelOpen)
        {
            LayoutPanel();
        }
        else
        {
            _panelOpen = open;
            Layout();
        }

        KeepFocus();
    }

    /// <summary>
    /// A hidden control must not keep the focus: the list takes it. A change applied while the focus leaves for another
    /// application leaves it there, because SetFocus would bring Precisio back.
    /// </summary>
    private void KeepFocus()
    {
        HWND focus = PInvoke.GetFocus();
        if (_hidden.Contains(focus) || (focus.IsNull && PInvoke.GetForegroundWindow() == _host.Window))
        {
            PInvoke.SetFocus(_list.Handle);
        }
    }

    /// <summary>Lets go of the selection, which closes the panel.</summary>
    private void ClosePanel()
    {
        if (_editor.Selected < 0)
        {
            return;
        }

        _editor.ClearSelection();
        _list.Refresh();
        LoadPanel();
        PInvoke.SetFocus(_list.Handle);
    }

    private void LoadForm()
    {
        ShowErrors([]);
        if (_editor.Selected < 0 || _editor.SelectedCount > 1 || _editor.Rows[_editor.Selected].IsBlockEnd)
        {
            _form = null;
            return;
        }

        ShowForm(StepForm.From(_editor.Rows[_editor.Selected].Step, DecimalSeparator));
    }

    /// <summary>Writes <paramref name="form"/> into the controls.</summary>
    private void ShowForm(StepForm form)
    {
        _form = form;
        _loading = true;
        try
        {
            SetFieldText(_duration, form.Duration);
            SetFieldText(_ticks, form.Ticks);
            SetFieldText(_x, form.X);
            SetFieldText(_y, form.Y);
            SetFieldText(_repeatCount, form.RepeatCount);
            _shownText = form.Text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            SetFieldText(_text, _shownText);
        }
        finally
        {
            _loading = false;
        }

        ShowChoices(form);
    }

    /// <summary>Marks the chosen segments and writes the selects and the key field, leaving the text fields alone.</summary>
    private void ShowChoices(StepForm form)
    {
        _form = form;
        Check(_holdSegments, (int)form.Hold);
        Check(_repeatSegments, form.Repeat == RepeatMode.Count ? 0 : 1);
        Check(_directionSegments, (int)form.Direction);
        Check(_keyActionSegments, (int)form.KeyAction);
        SetSelectText(_mouseButtonSelect, Strings.InspectorHoldMouse, MouseButtonName(form.Button));
        SetSelectText(_clickActionSelect, Strings.InspectorAction, ClickActionName(form.ClickAction));
        SetSelectText(_unitSelect, Strings.InspectorUnit, UnitName(form.Unit));
        SetSelectText(_positionSelect, Strings.InspectorPosition, PositionName(form.Position));
        _pick.Relabel();
        _keyCapture.Chord = form.Keys;
    }

    /// <summary>The form with what the text fields hold now.</summary>
    private StepForm ReadControls()
    {
        StepForm form = _form ?? throw new InvalidOperationException("No step is shown in the panel.");
        string text = _text.Text;
        return form with
        {
            Duration = _duration.Text,
            Ticks = _ticks.Text,
            X = _x.Text,
            Y = _y.Text,
            RepeatCount = _repeatCount.Text,
            Text = text == _shownText ? form.Text : text.Replace("\r\n", "\n"),
        };
    }

    /// <summary>Frames the fields in <paramref name="errors"/> in red and hands their message to the status row.</summary>
    private void ShowErrors(IReadOnlyList<StepFieldError> errors)
    {
        foreach (TextField field in _fields)
        {
            Func<string>? text = null;
            foreach (StepFieldError error in errors)
            {
                if (field.Field.Equals(error.Field))
                {
                    text = () => ErrorText(error.Error);
                    break;
                }
            }

            field.SetError(text);
        }

        SetError(errors.Count == 0 ? null : string.Join(" ", errors.Select(e => ErrorText(e.Error)).Distinct()));
    }

    private void SetError(string? error)
    {
        if (error != Error)
        {
            Error = error;
            _host.ErrorChanged();
        }
    }

    private ShortcutFocus FocusKind(HWND focus) =>
        focus == _keyCapture.Hwnd && _keyCapture.Capturing ? ShortcutFocus.KeyCapture
        : IsInspectorEdit(focus) ? ShortcutFocus.TextField
        : ShortcutFocus.Other;

    private bool IsInspectorEdit(HWND hwnd) => _fields.Exists(f => f.Edit == hwnd);

    /// <summary>
    /// Applies <paramref name="form"/> to the selected step as one undo entry. Fields that are not valid get a red
    /// frame and a message, and the step stays as it was; a form that changes nothing changes nothing, silently.
    /// </summary>
    private void Commit(StepForm form)
    {
        if (_form is null || _closing || _editor.Selected < 0 || _editor.Rows[_editor.Selected].IsBlockEnd)
        {
            return;
        }

        StepFormResult result = form.Read(_editor.Rows[_editor.Selected].Step);
        ShowChoices(form);
        if (result.Step is not { } step)
        {
            // Coordinates a choice filled in (Koordinat tetap, Pilih di layar) stay in the fields until the other
            // field is fixed; otherwise the next read would drop them.
            _loading = true;
            try
            {
                SetFieldText(_x, form.X);
                SetFieldText(_y, form.Y);
            }
            finally
            {
                _loading = false;
            }

            ShowErrors(result.Errors);
            LayoutPanel(); // The choice may need other fields.
            return;
        }

        if (_editor.Replace(step))
        {
            Applied(true);
        }
        else
        {
            ShowErrors([]);
            LayoutPanel();
        }
    }

    /// <summary>Commits the text field that has the focus, so a shortcut or closing sees what was typed.</summary>
    public void CommitFocusedField()
    {
        if (_form is not null && IsInspectorEdit(PInvoke.GetFocus()))
        {
            Commit(ReadControls());
        }
    }

    private void OnChordCaptured(KeyChord chord)
    {
        if (_form is not null)
        {
            Commit(ReadControls() with { Keys = chord });
        }
    }

    /// <returns><c>true</c> if <paramref name="id"/> is one of the panel's choices.</returns>
    private bool OnPanelButton(int id)
    {
        if (_form is not { } shown)
        {
            return false;
        }

        if (Segment(_holdSegments, id) is { } hold)
        {
            Commit(ReadControls().WithHold((HoldTargetKind)hold));
        }
        else if (Segment(_repeatSegments, id) is { } repeat)
        {
            Commit(ReadControls() with { Repeat = repeat == 0 ? RepeatMode.Count : RepeatMode.UntilStopped });
        }
        else if (Segment(_directionSegments, id) is { } direction)
        {
            Commit(ReadControls() with { Direction = (ScrollDirection)direction });
        }
        else if (Segment(_keyActionSegments, id) is { } keyAction)
        {
            Commit(ReadControls() with { KeyAction = (KeyStepAction)keyAction });
        }
        else if (id == _positionSelect.Id)
        {
            // Not Choose<PositionMode>: generic code over one more enum makes the .exe bigger.
            bool isFixed = shown.Position == PositionMode.Fixed;
            int chosen = PopupChoice.ChooseIndex(_host.Window, _positionSelect.Hwnd,
                [Strings.InspectorPositionCursor, Strings.InspectorPositionFixed], [!isFixed, isFixed], _palette, _fonts, _host.Modal);
            if (chosen >= 0)
            {
                PInvoke.GetCursorPos(out System.Drawing.Point cursor);
                Commit(chosen == 1
                    ? ReadControls().WithFixedPosition(new ScreenPoint(cursor.X, cursor.Y))
                    : ReadControls() with { Position = PositionMode.Cursor });
            }
        }
        else if (id == _mouseButtonSelect.Id)
        {
            MouseButton button = PopupChoice.Choose(_host.Window, _mouseButtonSelect.Hwnd,
                [.. Enum.GetValues<MouseButton>().Select(b => (b, MouseButtonName(b)))], shown.Button, _palette, _fonts, _host.Modal);
            Commit(ReadControls() with { Button = button });
        }
        else if (id == _clickActionSelect.Id)
        {
            ClickAction action = PopupChoice.Choose(_host.Window, _clickActionSelect.Hwnd,
                [.. shown.OfferedClickActions.Select(a => (a, ClickActionName(a)))], shown.ClickAction, _palette, _fonts, _host.Modal);
            Commit(ReadControls() with { ClickAction = action });
        }
        else if (id == _unitSelect.Id)
        {
            // The number stays as typed: "2" ms becomes "2" dtk, as with any number-and-unit field.
            DurationUnit unit = PopupChoice.Choose(_host.Window, _unitSelect.Hwnd,
                [.. Enum.GetValues<DurationUnit>().Select(u => (u, UnitName(u)))], shown.Unit, _palette, _fonts, _host.Modal);
            Commit(ReadControls() with { Unit = unit });
        }
        else if (id == _keyList.Id)
        {
            if (ChooseListKey(shown.Keys) is { } key)
            {
                Commit(ReadControls() with { Keys = ChordBuilder.Pick(shown.Keys, key) });
            }
        }
        else if (id == _pick.Id)
        {
            PickLocation();
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>The keys the field cannot capture; the modifiers already in <paramref name="chord"/> are ticked.</summary>
    private Key? ChooseListKey(KeyChord chord)
    {
        var items = new List<string?>();
        var keys = new List<Key?>();
        var hotkeyKeys = new List<Key>();
        foreach (KeyChord hotkey in _host.Hotkeys.ToDictionary().Values)
        {
            hotkeyKeys.Add(hotkey.Keys[^1]);
        }

        foreach (IReadOnlyList<Key> group in ChordBuilder.ListKeyGroups(hotkeyKeys))
        {
            // Groups: Precisio's hotkeys, Esc and Tab; the modifiers; left and right modifiers; F13 to F24; the rest.
            if (items.Count > 0)
            {
                items.Add(null);
                keys.Add(null);
            }

            foreach (Key key in group)
            {
                items.Add(key.Name);
                keys.Add(key);
            }
        }

        bool[] isChecked = [.. keys.Select(k => k is { IsModifier: true } key && chord.Keys.Contains(key))];
        int chosen = PopupChoice.ChooseIndex(_host.Window, _keyList.Hwnd, [.. items], isChecked, _palette, _fonts, _host.Modal);
        return chosen >= 0 ? keys[chosen] : null;
    }

    private void PickLocation()
    {
        LocationPicker.Show(point =>
        {
            if (point is { } picked && _form is not null && !_closing)
            {
                Commit(ReadControls() with
                {
                    Position = PositionMode.Fixed,
                    X = picked.X.ToString(CultureInfo.InvariantCulture),
                    Y = picked.Y.ToString(CultureInfo.InvariantCulture),
                });
            }

            PInvoke.SetForegroundWindow(_host.Window);
            if (!_closing && !_hidden.Contains(_pick.Hwnd))
            {
                PInvoke.SetFocus(_pick.Hwnd);
            }
        });
    }

    private static int? Segment(OwnerButton[] segments, int id)
    {
        int index = Array.FindIndex(segments, s => s.Id == id);
        return index >= 0 ? index : null;
    }

    private void OnFieldNotification(TextField field, uint notification)
    {
        switch (notification)
        {
            case Native.EN_SETFOCUS:
                if (field != _text)
                {
                    PInvoke.SendMessage(field.Edit, Native.EM_SETSEL, 0, -1);
                }

                InvalidateFrame(field);
                break;
            case Native.EN_KILLFOCUS:
                InvalidateFrame(field);
                if (!_loading && _form is not null)
                {
                    Commit(ReadControls());
                }

                break;
            case Native.EN_CHANGE when !_loading && field.HasError:
                field.SetError(null);
                InvalidateFrame(field);
                if (_fields.TrueForAll(f => !f.HasError))
                {
                    SetError(null);
                }

                break;
        }
    }

    private void InvalidateFrame(TextField field)
    {
        RECT frame = field.Frame;
        PInvoke.InvalidateRect(Handle, &frame, false);
    }

    /// <summary>
    /// A click on the frame of a field, beside the text or on its prefix or unit, is a click on the field: the EDIT is
    /// only as tall as a line of text.
    /// </summary>
    private void FocusFieldAt(int x, int y)
    {
        foreach (TextField field in _fields)
        {
            RECT frame = field.Frame;
            if (!_hidden.Contains(field.Edit) && x >= frame.left && x < frame.right && y >= frame.top && y < frame.bottom)
            {
                PInvoke.SetFocus(field.Edit);
                return;
            }
        }
    }

    private void LayoutPanel(ref Canvas measure)
    {
        _panelTexts.Clear();
        _tracks.Clear();
        var visible = new HashSet<HWND>();
        if (_panelOpen)
        {
            LayoutHeader(ref measure, visible);
            IReadOnlyList<PanelCell> cells = _editor.SelectedCount > 1 ? StepPanelLayout.Several
                : _form is null ? StepPanelLayout.BlockEnd
                : StepPanelLayout.For(_form);
            foreach (PanelCell cell in cells)
            {
                PlaceCell(cell, ref measure, visible);
            }
        }

        foreach (HWND hwnd in _panelControls)
        {
            bool show = visible.Contains(hwnd);
            if (show == _hidden.Contains(hwnd))
            {
                // Marked first: hiding the focused control moves the focus, which may lay the panel out again.
                if (show)
                {
                    _hidden.Remove(hwnd);
                }
                else
                {
                    _hidden.Add(hwnd);
                }

                PInvoke.ShowWindow(hwnd, show ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE);
            }
        }
    }

    /// <summary>What is selected on the left; Duplikat, Hapus and ✕ on the right.</summary>
    private void LayoutHeader(ref Canvas measure, HashSet<HWND> visible)
    {
        int top = _panelTop + S(StepPanelLayout.HeaderTop);
        int height = S(StepPanelLayout.HeaderHeight);
        int left = S(SidePadding);
        int right = S(SidePadding + StepPanelLayout.Width);
        foreach (OwnerButton button in new[] { _dismiss, _delete, _duplicate })
        {
            int width = button == _dismiss ? height : ButtonPainter.Width(ref measure, button, _fonts, _dpi, HeaderButtonPadding);
            right -= width;
            Show(button.Hwnd, Rect(right, top, width, height), visible);
        }

        StepRow row = _editor.Rows[_editor.Selected];
        bool several = _editor.SelectedCount > 1;
        _title = several
            ? Format(Strings.EditorSelectedSteps, StepText.Group(_editor.SelectedCount))
            : StepText.KindName(StepDefaults.KindOf(row.Step));
        _titleRect = Rect(left, top, Math.Min(measure.MeasureWidth(_title, _fonts.BodyStrong) + S(2), right - left), height);
        if (!several)
        {
            string which = row.IsBlockEnd ? Strings.EditorBlockEnd : Format(Strings.EditorStepNumber, StepText.Group(row.Number));
            _panelTexts.Add(new PanelText(which,
                new RECT { left = _titleRect.right + S(6), top = top, right = right - S(4), bottom = top + height }, PanelTextStyle.Line));
        }
    }

    private void Show(HWND hwnd, RECT rect, HashSet<HWND> visible)
    {
        Place(hwnd, rect);
        visible.Add(hwnd);
    }

    private void PlaceCell(PanelCell cell, ref Canvas measure, HashSet<HWND> visible)
    {
        // Both edges from their own design position, so cells of different rows line up at every scale.
        int left = S(SidePadding + cell.Left);
        int right = S(SidePadding + cell.Left + cell.Width);
        int labelTop = _panelTop + S(StepPanelLayout.LabelTop + (cell.Row * StepPanelLayout.RowStep));
        int top = _panelTop + S(StepPanelLayout.FieldTop + (cell.Row * StepPanelLayout.RowStep));
        var label = new RECT { left = left, top = labelTop, right = right, bottom = labelTop + S(StepPanelLayout.LabelHeight) };
        var control = new RECT { left = left, top = top, right = right, bottom = top + S(StepPanelLayout.FieldHeight) };
        void Label(string text) => _panelTexts.Add(new PanelText(text, label, PanelTextStyle.Line));
        void Help(string text) =>
            _panelTexts.Add(new PanelText(text, label with { bottom = label.top + S(2 * StepPanelLayout.LabelHeight) }, PanelTextStyle.Wrapped));

        switch (cell.Field)
        {
            case PanelField.HoldTarget:
                Label(Strings.InspectorHold);
                PlaceSegments(_holdSegments, control, ref measure, visible);
                break;

            case PanelField.RepeatMode:
                Label(Strings.InspectorRepeat);
                PlaceSegments(_repeatSegments, control, ref measure, visible);
                break;

            case PanelField.Direction:
                Label(Strings.InspectorDirection);
                PlaceSegments(_directionSegments, control, ref measure, visible);
                break;

            case PanelField.Keys:
                Label(Strings.InspectorKey);
                int listLeft = right - S(StepPanelLayout.KeyListWidth);
                Show(_keyCapture.Hwnd, control with { right = listLeft }, visible);
                Show(_keyList.Hwnd, control with { left = listLeft }, visible);
                break;

            case PanelField.MouseButton:
                Label(Strings.InspectorButton);
                Show(_mouseButtonSelect.Hwnd, control, visible);
                break;

            case PanelField.KeyAction:
                // The offered actions are the first ones of the enum, and the segments are in its order.
                Label(Strings.InspectorAction);
                PlaceSegments(_keyActionSegments[.._form!.OfferedKeyActions.Count], control, ref measure, visible);
                break;

            case PanelField.ClickAction:
                Label(Strings.InspectorAction);
                Show(_clickActionSelect.Hwnd, control, visible);
                break;

            case PanelField.Ticks:
                Label(Strings.InspectorTicks);
                PlaceField(_ticks, control, ref measure, visible);
                break;

            case PanelField.Rounds:
                Label(Strings.InspectorRounds);
                PlaceField(_repeatCount, control, ref measure, visible);
                break;

            case PanelField.Duration:
                Label(Strings.InspectorDuration);
                PlaceField(_duration, control, ref measure, visible);
                break;

            case PanelField.Unit:
                Show(_unitSelect.Hwnd, control, visible);
                break;

            case PanelField.Position:
                Label(Strings.InspectorPosition);
                Show(_positionSelect.Hwnd, control, visible);
                break;

            case PanelField.X:
                if (_form!.Kind == StepKind.Move)
                {
                    Label(Strings.InspectorPosition); // No choice before it that has the label.
                }

                PlaceField(_x, control, ref measure, visible);
                break;

            case PanelField.Y:
                PlaceField(_y, control, ref measure, visible);
                break;

            case PanelField.Pick:
                Show(_pick.Hwnd, control, visible);
                break;

            case PanelField.Text:
                Label(Strings.InspectorText);
                _panelTexts.Add(new PanelText(Strings.InspectorTextHelp, label, PanelTextStyle.Right));
                FieldPainter.Place(_text, control with { bottom = top + S(StepPanelLayout.TextHeight) }, ref measure, _fonts, _dpi,
                    multiline: true);
                visible.Add(_text.Edit);
                break;

            case PanelField.DurationHelp:
                string help = DurationHelp(_form!);
                int height = measure.MeasureHeight(help, _fonts.Small, right - left);
                int helpTop = top + Math.Max(0, (S(StepPanelLayout.FieldHeight) - height) / 2);
                _panelTexts.Add(new PanelText(help, control with { top = helpTop, bottom = helpTop + height }, PanelTextStyle.Wrapped));
                break;

            case PanelField.KeyHelp:
                string hotkeys = string.Join(", ", _host.Hotkeys.ToDictionary().Values);
                Help(string.Format(CultureInfo.CurrentCulture, Strings.KeyCaptureHelp, hotkeys));
                break;

            case PanelField.Summary:
                Label(RepeatSummary((RepeatStep)_editor.Rows[_editor.Selected].Step));
                break;

            case PanelField.SelectionHelp:
                Help(Strings.EditorSelectionHelp);
                break;

            case PanelField.BlockEndHelp:
                Help(Strings.EditorBlockEndHelp);
                break;
        }
    }

    private void PlaceField(TextField field, RECT frame, ref Canvas measure, HashSet<HWND> visible)
    {
        FieldPainter.Place(field, frame, ref measure, _fonts, _dpi);
        visible.Add(field.Edit);
    }

    /// <summary>Segments side by side on one track.</summary>
    private void PlaceSegments(OwnerButton[] segments, RECT track, ref Canvas measure, HashSet<HWND> visible)
    {
        _tracks.Add(track);

        // The chosen label is the bold one, so every label is measured as if it were chosen.
        var labels = new int[segments.Length];
        for (int i = 0; i < segments.Length; i++)
        {
            labels[i] = measure.MeasureWidth(segments[i].Text, _fonts.BodyStrong);
        }

        int inset = S(TrackInset);
        int[] ends = SegmentTrack.Ends(labels, track.right - track.left - (2 * inset), S(SegmentSpace));
        int start = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            Show(segments[i].Hwnd, new RECT
            {
                left = track.left + inset + start, top = track.top + inset,
                right = track.left + inset + ends[i], bottom = track.bottom - inset,
            }, visible);
            start = ends[i];
        }
    }

    private static string DurationHelp(StepForm form) => form.Kind == StepKind.Wait
        ? Strings.InspectorWaitHelp
        : Format(Strings.InspectorHoldHelp, form.Keys);

    private void PaintPanel(ref Canvas canvas, RECT client)
    {
        Palette p = _palette;
        canvas.Fill(client with { top = _panelTop, bottom = _panelTop + Math.Max(1, S(1)) }, p.Border);
        canvas.Label(_title, _titleRect, _fonts.BodyStrong, p.Foreground);
        foreach (RECT track in _tracks)
        {
            canvas.FillRounded(track, S(8), p.Muted);
        }

        foreach (PanelText text in _panelTexts)
        {
            if (text.Style == PanelTextStyle.Wrapped)
            {
                canvas.Text(text.Text, text.Rect, _fonts.Small, p.MutedForeground, DRAW_TEXT_FORMAT.DT_WORDBREAK);
            }
            else
            {
                canvas.Label(text.Text, text.Rect, _fonts.Small, p.MutedForeground,
                    text.Style == PanelTextStyle.Right ? DRAW_TEXT_FORMAT.DT_RIGHT : DRAW_TEXT_FORMAT.DT_LEFT);
            }
        }

        HWND focus = PInvoke.GetFocus();
        foreach (TextField field in _fields)
        {
            if (!_hidden.Contains(field.Edit))
            {
                FieldPainter.PaintFrame(ref canvas, field, focus == field.Edit, p, _fonts, _dpi);
            }
        }
    }

    private static string RepeatSummary(RepeatStep repeat)
    {
        // A block inside that never ends: there is no time per pass, nor a total.
        if (MacroAnalyzer.TotalDurationUs(repeat.Steps) is not { } once)
        {
            return StepText.Summary(repeat.Steps);
        }

        long stepCount = MacroSummary.CountSteps(repeat.Steps);
        string count = StepText.Group(stepCount);
        string round = StepText.Duration(once);
        return MacroAnalyzer.TotalDurationUs(StepList.Of(repeat)) is { } total
            ? Format(Plural.Pick(stepCount, Strings.InspectorRepeatSummaryOne, Strings.InspectorRepeatSummary), count, round,
                StepText.Duration(total))
            : Format(Plural.Pick(stepCount, Strings.InspectorRepeatForeverSummaryOne, Strings.InspectorRepeatForeverSummary),
                count, round);
    }

    private void SetFieldText(TextField field, string text)
    {
        if (field.Text != text)
        {
            PInvoke.SetWindowText(field.Edit, text);
        }
    }

    private static void Check(OwnerButton[] segments, int index)
    {
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i].Checked = i == index;
        }
    }

    /// <summary>The select paints its value; its window text, which screen readers read, also names the field.</summary>
    private static void SetSelectText(OwnerButton select, string label, string value)
    {
        if (select.Text == value)
        {
            return;
        }

        select.Text = value;
        PInvoke.SetWindowText(select.Hwnd, label + ": " + value);
        PInvoke.InvalidateRect(select.Hwnd, (RECT*)null, false);
    }

    private static string MouseButtonName(MouseButton button) => button switch
    {
        MouseButton.Left => Strings.ButtonLeft,
        MouseButton.Right => Strings.ButtonRight,
        MouseButton.Middle => Strings.ButtonMiddle,
        MouseButton.X1 => Strings.ButtonX1,
        _ => Strings.ButtonX2,
    };

    private static string ClickActionName(ClickAction action) => action switch
    {
        ClickAction.Single => Strings.ClickSingle,
        ClickAction.Double => Strings.ClickDouble,
        ClickAction.Hold => Strings.InspectorActionHold,
        ClickAction.Down => Strings.InspectorClickDown,
        _ => Strings.InspectorClickUp,
    };

    private static string PositionName(PositionMode mode) =>
        mode == PositionMode.Fixed ? Strings.InspectorPositionFixed : Strings.InspectorPositionCursor;

    private static string UnitName(DurationUnit unit) => unit switch
    {
        DurationUnit.Milliseconds => Strings.DurationMs,
        DurationUnit.Seconds => Strings.DurationSeconds,
        _ => Strings.DurationMinutes,
    };

    private static string ErrorText(StepFormError error) => error switch
    {
        StepFormError.NotANumber => Strings.StepErrorNotANumber,
        StepFormError.WrongDecimalSeparator => Strings.StepErrorDecimalSeparator,
        StepFormError.DurationTooLong => Strings.StepErrorDurationTooLong,
        StepFormError.DurationTooShort => Strings.StepErrorDurationTooShort,
        StepFormError.NotAWholeNumber => Strings.StepErrorNotAWholeNumber,
        StepFormError.TicksOutOfRange => Strings.StepErrorTicks,
        StepFormError.RepeatCountOutOfRange => Strings.StepErrorRounds,
        StepFormError.TextEmpty => Strings.StepErrorTextEmpty,
        _ => Strings.StepErrorTextTooLong,
    };

    private sealed record PanelText(string Text, RECT Rect, PanelTextStyle Style);
}
