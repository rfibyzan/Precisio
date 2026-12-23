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
/// The settings panel on the right. Every control is created once and shown or hidden per step kind, so moving
/// through the list does not flicker and the Tab order stays put. Rows come from <see cref="InspectorLayout"/>.
/// </summary>
internal sealed unsafe partial class EditorWindow
{
    private const int FirstFieldId = 300;
    private const int KeyCaptureId = 390;
    private const int StaticId = 0xFFFF;
    private const int FieldHeight = 36;
    private const int KeyFieldHeight = 44;
    private const int TrackInset = 3;
    private const int DurationFieldWidth = 80;
    private const int UnitWidth = 76;
    private const int TicksFieldWidth = 80;
    private const int RoundsFieldWidth = 136;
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

    /// <summary>The selected step as the panel shows it, or <c>null</c> for no step or a block end.</summary>
    private StepForm? _form;

    /// <summary>Set while the panel writes values into its fields, so their change notifications are ignored.</summary>
    private bool _loading;

    /// <summary>Set once closing is decided, so focus leaving a field while the window goes away changes nothing.</summary>
    private bool _closing;

    /// <summary>The message of the fields that are not valid, or <c>null</c>.</summary>
    private string? _error;

    /// <summary>The text field's contents as loaded (with CR LF), to tell an edit from a line-ending difference.</summary>
    private string _shownText = "";

    private OwnerButton[] _holdSegments = [];
    private OwnerButton[] _repeatSegments = [];
    private OwnerButton[] _directionSegments = [];
    private KeyCaptureField _keyCapture = null!;
    private OwnerButton _keyList = null!;
    private OwnerButton[] _keyActionSegments = [];
    private OwnerButton _mouseButtonSelect = null!;
    private OwnerButton _clickActionSelect = null!;
    private TextField _ticks = null!;
    private OwnerButton[] _positionSegments = [];
    private TextField _x = null!;
    private TextField _y = null!;
    private OwnerButton _pick = null!;
    private TextField _duration = null!;
    private OwnerButton _unitSelect = null!;
    private TextField _repeatCount = null!;
    private TextField _text = null!;

    private enum PanelTextStyle
    {
        Label,
        Help,
        HelpWrapped,
        Error,
    }

    private static char DecimalSeparator => StepText.Units.DecimalSeparator;

    /// <summary>Creates the panel's controls. The order is the Tab order of every panel.</summary>
    private void CreatePanel()
    {
        _holdSegments = AddSegments(() => Strings.InspectorHold, () => Strings.InspectorHoldKeys, () => Strings.InspectorHoldMouse);
        _repeatSegments = AddSegments(() => Strings.InspectorRepeat,
            () => Strings.InspectorRepeatCount, () => Strings.InspectorRepeatForever);
        _directionSegments = AddSegments(() => Strings.InspectorDirection, () => Strings.InspectorScrollUp,
            () => Strings.InspectorScrollDown, () => Strings.InspectorScrollLeft, () => Strings.InspectorScrollRight);
        _keyCapture = KeyCaptureField.Create(Handle, KeyCaptureId, () => Strings.KeyCaptureLabel, OnChordCaptured,
            _palette, _fonts, _dpi);
        _panelControls.Add(_keyCapture.Hwnd);
        _keyList = AddPanelButton(ButtonKind.Select, () => Strings.KeyCaptureList);
        _keyActionSegments = AddSegments(() => Strings.InspectorAction,
            () => Strings.InspectorKeyPress, () => Strings.InspectorActionHold, () => Strings.InspectorKeyDown, () => Strings.InspectorKeyUp);
        _mouseButtonSelect = AddPanelButton(ButtonKind.Select, label: null);
        _clickActionSelect = AddPanelButton(ButtonKind.Select, label: null);
        _ticks = AddPanelField(StepField.Ticks, () => Strings.InspectorTicks, 3, digitsOnly: true);
        _positionSegments = AddSegments(() => Strings.InspectorPosition,
            () => Strings.InspectorPositionCursor, () => Strings.InspectorPositionFixed);
        _x = AddPanelField(StepField.X, () => Strings.InspectorX, 11, prefix: Strings.InspectorX);
        _y = AddPanelField(StepField.Y, () => Strings.InspectorY, 11, prefix: Strings.InspectorY);
        _pick = AddPanelButton(ButtonKind.Outline, () => Strings.InspectorPick);
        _duration = AddPanelField(StepField.Duration, () => Strings.InspectorDuration, 24);
        _unitSelect = AddPanelButton(ButtonKind.Select, label: null);
        _repeatCount = AddPanelField(StepField.RepeatCount, () => Strings.InspectorRounds, 7, suffix: () => Strings.SuffixTimes,
            digitsOnly: true);
        _text = AddPanelField(StepField.Text, () => Strings.InspectorText, TypeTextStep.MaxLength, multiline: true);
    }

    private OwnerButton AddPanelButton(ButtonKind kind, Func<string>? label, Func<string>? accessibleName = null)
    {
        OwnerButton button = AddButton(kind, label, hint: null, accessibleName);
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

        var textField = new TextField(edit, id, field, label, suffix) { Prefix = prefix, NameLabel = name };
        textField.Relabel();
        _fields.Add(textField);
        _panelControls.Add(edit);
        return textField;
    }

    /// <summary>
    /// A multi-line EDIT asks for every key. Tab goes back to the dialog manager so the keyboard is never trapped,
    /// and Esc too: in a dialog a multi-line EDIT answers Esc by closing its parent, here the editor.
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

    /// <summary>Shows the selected step in the panel, dropping any text that was not valid.</summary>
    private void LoadInspector()
    {
        LoadForm();
        LayoutInspector();
        RedrawInspector();

        HWND focus = PInvoke.GetFocus();
        if (_hidden.Contains(focus))
        {
            PInvoke.SetFocus(_list.Handle);
        }
    }

    private void LoadForm()
    {
        _error = null;
        foreach (TextField field in _fields)
        {
            field.SetError(null);
        }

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
        Check(_positionSegments, (int)form.Position);
        SetSelectText(_mouseButtonSelect, Strings.InspectorHoldMouse, MouseButtonName(form.Button));
        SetSelectText(_clickActionSelect, Strings.InspectorAction, ClickActionName(form.ClickAction));
        SetSelectText(_unitSelect, Strings.InspectorUnit, UnitName(form.Unit));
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

    /// <summary>Frames the fields in <paramref name="errors"/> in red and shows their message above the separator.</summary>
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

        _error = errors.Count == 0 ? null : string.Join(" ", errors.Select(e => ErrorText(e.Error)).Distinct());
        LayoutInspector();
        RedrawInspector();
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
            return;
        }

        if (_editor.Replace(step))
        {
            Applied(true);
        }
        else
        {
            ShowErrors([]);
        }
    }

    /// <summary>Commits the text field that has the focus, so a shortcut or closing sees what was typed.</summary>
    private void CommitFocusedField()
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
        else if (Segment(_positionSegments, id) is { } position)
        {
            PInvoke.GetCursorPos(out System.Drawing.Point cursor);
            Commit((PositionMode)position == PositionMode.Fixed
                ? ReadControls().WithFixedPosition(new ScreenPoint(cursor.X, cursor.Y))
                : ReadControls() with { Position = PositionMode.Cursor });
        }
        else if (id == _mouseButtonSelect.Id)
        {
            MouseButton button = PopupChoice.Choose(Handle, _mouseButtonSelect.Hwnd,
                [.. Enum.GetValues<MouseButton>().Select(b => (b, MouseButtonName(b)))], shown.Button, _palette, _fonts, _host.Modal);
            Commit(ReadControls() with { Button = button });
        }
        else if (id == _clickActionSelect.Id)
        {
            ClickAction action = PopupChoice.Choose(Handle, _clickActionSelect.Hwnd,
                [.. shown.OfferedClickActions.Select(a => (a, ClickActionName(a)))], shown.ClickAction, _palette, _fonts, _host.Modal);
            Commit(ReadControls() with { ClickAction = action });
        }
        else if (id == _unitSelect.Id)
        {
            // The number stays as typed: "2" ms becomes "2" dtk, as with any number-and-unit field.
            DurationUnit unit = PopupChoice.Choose(Handle, _unitSelect.Hwnd,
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
        int chosen = PopupChoice.ChooseIndex(Handle, _keyList.Hwnd, [.. items], isChecked, _palette, _fonts, _host.Modal);
        return chosen >= 0 ? keys[chosen] : null;
    }

    private void PickLocation()
    {
        LocationPicker.Show(point =>
        {
            if (point is { } picked && _form is not null)
            {
                Commit(ReadControls() with
                {
                    Position = PositionMode.Fixed,
                    X = picked.X.ToString(CultureInfo.InvariantCulture),
                    Y = picked.Y.ToString(CultureInfo.InvariantCulture),
                });
            }

            PInvoke.SetForegroundWindow(Handle);
            if (!_hidden.Contains(_pick.Hwnd))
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
                if (_fields.TrueForAll(f => !f.HasError))
                {
                    _error = null;
                    LayoutInspector();
                    RedrawInspector();
                }
                else
                {
                    InvalidateFrame(field);
                }

                break;
        }
    }

    private void InvalidateFrame(TextField field)
    {
        RECT frame = field.Frame;
        PInvoke.InvalidateRect(Handle, &frame, false);
    }

    private void LayoutInspector(ref Canvas measure)
    {
        _panelTexts.Clear();
        _tracks.Clear();
        var visible = new HashSet<HWND>();
        int left = _inspector.left;
        int width = _inspector.right - _inspector.left;
        _eyebrow = Rect(left, _inspector.top, width, S(16));
        _title = Rect(left, _eyebrow.bottom + S(2), width, S(24));
        _separator = default;

        if (_editor.Selected >= 0)
        {
            StepRow row = _editor.Rows[_editor.Selected];
            StepKind kind = StepDefaults.KindOf(row.Step);
            StepForm? form = _form;
            IReadOnlyList<InspectorRow> rows = _editor.SelectedCount > 1 ? InspectorLayout.SelectionRows()
                : InspectorLayout.Rows(kind,
                    form?.Hold ?? HoldTargetKind.Keys, form?.Position ?? PositionMode.Cursor, form?.Repeat ?? RepeatMode.Count,
                    form?.HasDuration ?? false, _error is not null, blockEnd: form is null);
            var choices = new Queue<Choice>(form is null ? [] : ChoicesFor(kind, form));

            int top = _inspector.top;
            foreach (InspectorRow inspectorRow in rows)
            {
                RECT rect = Rect(left, top, width, S(InspectorLayout.Height(inspectorRow)));
                switch (inspectorRow)
                {
                    case InspectorRow.Choice:
                        PlaceChoice(choices.Dequeue(), rect, ref measure, visible);
                        break;
                    case InspectorRow.Pair:
                        int half = (width - S(InspectorLayout.Gap)) / 2;
                        PlaceChoice(new Choice(Strings.InspectorHoldMouse, [_mouseButtonSelect]),
                            Rect(left, top, half, rect.bottom - top), ref measure, visible);
                        PlaceChoice(new Choice(Strings.InspectorAction, [_clickActionSelect]),
                            Rect(rect.right - half, top, half, rect.bottom - top), ref measure, visible);
                        break;
                    case InspectorRow.KeyCapture:
                        PlaceKeyCapture(rect, visible);
                        break;
                    case InspectorRow.Number:
                        PlaceNumber(form!, rect, ref measure, visible);
                        break;
                    case InspectorRow.Coordinates:
                        PlaceCoordinates(rect, ref measure, visible);
                        break;
                    case InspectorRow.Text:
                        PlaceText(rect, ref measure, visible);
                        break;
                    case InspectorRow.Summary:
                        string summary = _editor.SelectedCount > 1 ? Strings.EditorSelectionHelp : RepeatSummary((RepeatStep)row.Step);
                        _panelTexts.Add(new PanelText(summary, rect, PanelTextStyle.Help));
                        break;
                    case InspectorRow.Error:
                        _panelTexts.Add(new PanelText(_error ?? string.Empty, rect, PanelTextStyle.Error));
                        break;
                    case InspectorRow.Separator:
                        _separator = Rect(left, top, width, Math.Max(1, S(1)));
                        break;
                    case InspectorRow.Actions:
                        int duplicateWidth = ButtonPainter.Width(ref measure, _duplicate, _fonts, _dpi);
                        Place(_duplicate.Hwnd, Rect(left, top, duplicateWidth, S(ButtonHeight)));
                        int deleteWidth = ButtonPainter.Width(ref measure, _delete, _fonts, _dpi);
                        Place(_delete.Hwnd, Rect(left + duplicateWidth + S(8), top, deleteWidth, S(ButtonHeight)));
                        visible.Add(_duplicate.Hwnd);
                        visible.Add(_delete.Hwnd);
                        break;
                }

                top = rect.bottom + S(InspectorLayout.Gap);
            }
        }

        foreach (HWND hwnd in _panelControls.Append(_duplicate.Hwnd).Append(_delete.Hwnd))
        {
            bool show = visible.Contains(hwnd);
            if (show == _hidden.Contains(hwnd))
            {
                PInvoke.ShowWindow(hwnd, show ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE);
                if (show)
                {
                    _hidden.Remove(hwnd);
                }
                else
                {
                    _hidden.Add(hwnd);
                }
            }
        }
    }

    /// <summary>The choice rows of a panel, top to bottom; <see cref="InspectorLayout.Rows"/> decides how many.</summary>
    private Choice[] ChoicesFor(StepKind kind, StepForm form)
    {
        var hold = new Choice(Strings.InspectorHold, _holdSegments);
        var position = new Choice(Strings.InspectorPosition, _positionSegments);
        return kind switch
        {
            StepKind.Click => [position],
            StepKind.Scroll => [new Choice(Strings.InspectorDirection, _directionSegments), position],
            // The offered actions are the first ones of the enum, and the segments are in its order.
            StepKind.Key => [new Choice(Strings.InspectorAction, _keyActionSegments[..form.OfferedKeyActions.Count])],
            StepKind.HoldWhile when form.Hold == HoldTargetKind.Keys => [hold],
            StepKind.HoldWhile => [hold, new Choice(Strings.InspectorHoldMouse, [_mouseButtonSelect]), position],
            StepKind.Repeat => [new Choice(Strings.InspectorRepeat, _repeatSegments)],
            _ => [],
        };
    }

    /// <summary>A label, and below it a select or a segmented track.</summary>
    private void PlaceChoice(Choice choice, RECT rect, ref Canvas measure, HashSet<HWND> visible)
    {
        int width = rect.right - rect.left;
        _panelTexts.Add(new PanelText(choice.Label, Rect(rect.left, rect.top, width, S(16)), PanelTextStyle.Label));
        RECT control = Rect(rect.left, rect.top + S(24), width, S(FieldHeight));
        if (choice.Controls is [{ Kind: ButtonKind.Select } select])
        {
            Place(select.Hwnd, control);
            visible.Add(select.Hwnd);
            return;
        }

        _tracks.Add(control);
        int inner = width - 2 * S(TrackInset);
        int[] ends = SegmentEnds(choice.Controls, inner, ref measure);
        for (int i = 0; i < choice.Controls.Length; i++)
        {
            int start = i == 0 ? 0 : ends[i - 1];
            Place(choice.Controls[i].Hwnd, Rect(control.left + S(TrackInset) + start, control.top + S(TrackInset), ends[i] - start,
                S(FieldHeight) - 2 * S(TrackInset)));
            visible.Add(choice.Controls[i].Hwnd);
        }
    }

    /// <summary>
    /// Where each segment of a track ends. The segments are equally wide, unless a label needs more than its share:
    /// then every label gets the same space around it, so none is cut.
    /// </summary>
    private int[] SegmentEnds(OwnerButton[] segments, int width, ref Canvas measure)
    {
        // The chosen label is the bold one, so every label is measured as if it were chosen.
        var labels = new int[segments.Length];
        int widest = 0;
        int total = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            labels[i] = measure.MeasureWidth(segments[i].Text, _fonts.BodyStrong);
            widest = Math.Max(widest, labels[i]);
            total += labels[i];
        }

        bool equal = widest + 2 * S(8) <= width / segments.Length;
        var ends = new int[segments.Length];
        int used = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            used += labels[i];
            ends[i] = equal ? width * (i + 1) / segments.Length : used + (width - total) * (i + 1) / segments.Length;
        }

        return ends;
    }

    private void PlaceKeyCapture(RECT rect, HashSet<HWND> visible)
    {
        int width = rect.right - rect.left;
        _panelTexts.Add(new PanelText(Strings.KeyCaptureLabel, Rect(rect.left, rect.top, width, S(16)), PanelTextStyle.Label));
        Place(_keyCapture.Hwnd, Rect(rect.left, rect.top + S(24), width, S(KeyFieldHeight)));
        string hotkeys = string.Join(", ", _host.Hotkeys.ToDictionary().Values);
        _panelTexts.Add(new PanelText(string.Format(CultureInfo.CurrentCulture, Strings.KeyCaptureHelp, hotkeys), Rect(rect.left, rect.top + S(76), width, S(32)), PanelTextStyle.HelpWrapped));
        Place(_keyList.Hwnd, Rect(rect.left, rect.top + S(116), width, S(FieldHeight)));
        visible.Add(_keyCapture.Hwnd);
        visible.Add(_keyList.Hwnd);
    }

    /// <summary>Label and help on the left, the number field (and its unit) on the right.</summary>
    private void PlaceNumber(StepForm form, RECT rect, ref Canvas measure, HashSet<HWND> visible)
    {
        (string label, string help, TextField field, int fieldWidth, OwnerButton? unit) = form.Kind switch
        {
            StepKind.Wait => (Strings.InspectorDuration, Strings.InspectorWaitHelp, _duration, DurationFieldWidth, _unitSelect),
            StepKind.Key or StepKind.Click => (Strings.InspectorDuration,
                StepText.Capitalize(Format(Strings.InspectorHoldHelp, StepText.Target(HeldBy(form)))),
                _duration, DurationFieldWidth, _unitSelect),
            StepKind.Scroll => (Strings.InspectorTicks, Strings.InspectorTicksHelp, _ticks, TicksFieldWidth, (OwnerButton?)null),
            _ => (Strings.InspectorRounds, Strings.InspectorRoundsHelp, _repeatCount, RoundsFieldWidth, null),
        };

        int top = rect.top + (rect.bottom - rect.top - S(FieldHeight)) / 2;
        int right = rect.right;
        if (unit is not null)
        {
            Place(unit.Hwnd, Rect(right - S(UnitWidth), top, S(UnitWidth), S(FieldHeight)));
            visible.Add(unit.Hwnd);
            right -= S(UnitWidth) + S(8);
        }

        FieldPainter.Place(field, Rect(right - S(fieldWidth), top, S(fieldWidth), S(FieldHeight)), ref measure, _fonts, _dpi);
        visible.Add(field.Edit);

        int textWidth = right - S(fieldWidth) - S(12) - rect.left;
        _panelTexts.Add(new PanelText(label, Rect(rect.left, rect.top, textWidth, S(16)), PanelTextStyle.Label));
        _panelTexts.Add(new PanelText(help, Rect(rect.left, rect.top + S(20), textWidth, S(16)), PanelTextStyle.Help));
    }

    private static HoldTarget HeldBy(StepForm form) =>
        form.Kind == StepKind.Key ? new HeldKeys(form.Keys) : new HeldMouseButton(form.Button, null);

    /// <summary>X, Y and "Pilih di layar" side by side.</summary>
    private void PlaceCoordinates(RECT rect, ref Canvas measure, HashSet<HWND> visible)
    {
        int pickWidth = ButtonPainter.Width(ref measure, _pick, _fonts, _dpi);
        int fieldWidth = (rect.right - rect.left - pickWidth - 2 * S(8)) / 2;
        int height = S(FieldHeight);
        FieldPainter.Place(_x, Rect(rect.left, rect.top, fieldWidth, height), ref measure, _fonts, _dpi);
        FieldPainter.Place(_y, Rect(rect.left + fieldWidth + S(8), rect.top, fieldWidth, height), ref measure, _fonts, _dpi);
        Place(_pick.Hwnd, Rect(rect.right - pickWidth, rect.top, pickWidth, height));
        visible.Add(_x.Edit);
        visible.Add(_y.Edit);
        visible.Add(_pick.Hwnd);
    }

    private void PlaceText(RECT rect, ref Canvas measure, HashSet<HWND> visible)
    {
        int width = rect.right - rect.left;
        _panelTexts.Add(new PanelText(Strings.InspectorText, Rect(rect.left, rect.top, width, S(16)), PanelTextStyle.Label));
        FieldPainter.Place(_text, Rect(rect.left, rect.top + S(24), width, S(120)), ref measure, _fonts, _dpi, multiline: true);
        _panelTexts.Add(new PanelText(Strings.InspectorTextHelp, Rect(rect.left, rect.top + S(152), width, S(16)), PanelTextStyle.Help));
        visible.Add(_text.Edit);
    }

    private void PaintPanel(ref Canvas canvas)
    {
        Palette p = _palette;
        foreach (RECT track in _tracks)
        {
            canvas.FillRounded(track, S(8), p.Muted);
        }

        foreach (PanelText text in _panelTexts)
        {
            switch (text.Style)
            {
                case PanelTextStyle.Label:
                    canvas.Label(text.Text, text.Rect, _fonts.Small, p.Foreground);
                    break;
                case PanelTextStyle.Help:
                    canvas.Label(text.Text, text.Rect, _fonts.Small, p.MutedForeground);
                    break;
                case PanelTextStyle.HelpWrapped:
                    canvas.Text(text.Text, text.Rect, _fonts.Small, p.MutedForeground, DRAW_TEXT_FORMAT.DT_WORDBREAK);
                    break;
                default:
                    canvas.Label(text.Text, text.Rect, _fonts.Small, p.DestructiveText);
                    break;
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

        if (_separator.bottom > _separator.top)
        {
            canvas.Fill(_separator, p.Border);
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

    private readonly record struct Choice(string Label, OwnerButton[] Controls);

    private sealed record PanelText(string Text, RECT Rect, PanelTextStyle Style);
}
