using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>The main window's tabs. Controls of the hidden tab are hidden.</summary>
internal enum Page
{
    AutoClicker,
    Macro,
}

internal enum ButtonKind
{
    /// <summary>One half of the tab switch.</summary>
    Segment,

    /// <summary>Shows the current choice; opens a menu of the others.</summary>
    Select,

    Radio,

    /// <summary>A box with a check mark when <see cref="OwnerButton.Checked"/>, and the label after it.</summary>
    Checkbox,
    Primary,

    /// <summary>Filled with the secondary colour: the editor's Save.</summary>
    Secondary,

    /// <summary>No fill or border; red text when <see cref="OwnerButton.Danger"/> (Delete).</summary>
    Ghost,
    Outline,

    /// <summary>
    /// ▾ at the right end of a <see cref="KeyCaptureField"/>, inside the same frame: opens the list of every key.
    /// </summary>
    KeyList,

    /// <summary>✕: closes the panel it is in.</summary>
    Dismiss,
}

/// <summary>A native BUTTON with <c>BS_OWNERDRAW</c>: Windows handles focus, keys and accessibility; we paint it.</summary>
internal sealed unsafe class OwnerButton
{
    private bool _checked;

    public OwnerButton(HWND hwnd, int id, ButtonKind kind, string text)
    {
        Hwnd = hwnd;
        Id = id;
        Kind = kind;
        Text = text;
        ButtonAccessibility.Attach(hwnd, kind);
        Motion = new ButtonMotion(this);
    }

    public HWND Hwnd { get; }

    public int Id { get; }

    public ButtonKind Kind { get; set; }

    /// <summary>The hover colour and the check mark on their way.</summary>
    public ButtonMotion Motion { get; }

    /// <summary>The track a segment is in; set by <see cref="SegmentGroup"/>.</summary>
    public SegmentGroup? Group { get; set; }

    public string Text { get; set; }

    /// <summary>Where <see cref="Text"/> comes from, read again by <see cref="Relabel"/>.</summary>
    public Func<string>? Label { get; init; }

    /// <summary>
    /// The name screen readers hear, when it is not <see cref="Text"/>: a radio or a segment named with its group, a
    /// select named with its label.
    /// </summary>
    public Func<string>? AccessibleName { get; init; }

    /// <summary>Drawn before the label of a segment or a run button.</summary>
    public ButtonIcon Icon { get; set; }

    /// <summary>Keyboard shortcut shown after the label, such as "F6".</summary>
    public string? Hint { get; set; }

    /// <summary>
    /// For a <see cref="ButtonKind.KeyList"/>: the key field it ends. While the field has the focus, its ring goes round
    /// both.
    /// </summary>
    public HWND Beside { get; init; }

    /// <summary>Selected tab, chosen radio or ticked checkbox. Setting it repaints the button and tells screen readers.</summary>
    public bool Checked
    {
        get => _checked;
        set
        {
            if (value != _checked)
            {
                _checked = value;
                ButtonAccessibility.SetChecked(Hwnd, value);
                Motion.SetChecked(value);
                if (value)
                {
                    Group?.Choose(this);
                }
            }
        }
    }

    /// <summary>The tab this control belongs to, or <c>null</c> for one shown on every tab.</summary>
    public Page? Page { get; init; }

    /// <summary>Draw a primary button in the destructive colour (Stop).</summary>
    public bool Danger { get; set; }

    /// <summary>Reads <see cref="Label"/> and <see cref="AccessibleName"/> again, after what they say changed.</summary>
    public void Relabel()
    {
        if (Label is not null)
        {
            Text = Label();
        }

        if (Label is not null || AccessibleName is not null)
        {
            PInvoke.SetWindowText(Hwnd, AccessibleName?.Invoke() ?? Text); // Screen readers read the window text.
            PInvoke.InvalidateRect(Hwnd, (RECT*)null, false);
        }
    }
}

/// <summary>A native EDIT inside a frame the main window paints, with an optional unit after the value.</summary>
internal sealed unsafe class TextField(HWND edit, int id, Enum field, Func<string> name, Func<string>? suffix)
{
    private Func<string>? _error;

    public HWND Edit { get; } = edit;

    public int Id { get; } = id;

    /// <summary>Which form field this is: an <c>AutoClickerField</c> or a <c>PlaybackField</c>.</summary>
    public Enum Field { get; } = field;

    /// <summary>The tab this control belongs to, or <c>null</c> for one shown on every tab.</summary>
    public Page? Page { get; init; }

    /// <summary>What the field is called in error messages.</summary>
    public string Name => name();

    public string? Suffix => suffix?.Invoke();

    /// <summary>Text painted inside the frame before the value, such as "X".</summary>
    public string? Prefix { get; init; }

    /// <summary>Less space around the value, for the narrow fields of the step panel.</summary>
    public bool Compact { get; init; }

    /// <summary>
    /// The STATIC created right before the EDIT, never seen, where screen readers take the field's name from.
    /// </summary>
    public required HWND NameLabel { get; init; }

    /// <summary>
    /// Writes <see cref="NameLabel"/>: the name, the unit painted after the value, and what is wrong with the value.
    /// Call it once the field exists.
    /// </summary>
    public void Relabel()
    {
        string text = Suffix is { } unit && unit != Name ? Name + ", " + unit : Name;
        if (_error is not null)
        {
            text += ". " + _error();
        }

        PInvoke.SetWindowText(NameLabel, text);
        PInvoke.NotifyWinEvent(PInvoke.EVENT_OBJECT_NAMECHANGE, Edit, (int)OBJECT_IDENTIFIER.OBJID_CLIENT, 0);
    }

    /// <summary>The painted frame, in the main window's client coordinates.</summary>
    public RECT Frame { get; set; }

    public bool HasError => _error is not null;

    /// <summary>
    /// What is wrong with the value, or <c>null</c>. It shows as a red frame here and as text elsewhere in the window,
    /// so screen readers hear it with the field's name.
    /// </summary>
    public void SetError(Func<string>? error)
    {
        if (error is not null || _error is not null)
        {
            _error = error;
            Relabel();
        }
    }

    public string Text
    {
        get
        {
            int length = PInvoke.GetWindowTextLength(Edit);
            if (length == 0)
            {
                return string.Empty;
            }

            Span<char> buffer = length < 128 ? stackalloc char[length + 1] : new char[length + 1];
            int copied = PInvoke.GetWindowText(Edit, buffer);
            return new string(buffer[..copied]);
        }
    }
}

/// <summary>Window styles, messages and notifications CsWin32 has no typed form for.</summary>
internal static class Native
{
    public const uint BS_OWNERDRAW = 0x000B;

    /// <summary>The button reports BN_SETFOCUS and BN_KILLFOCUS.</summary>
    public const uint BS_NOTIFY = 0x4000;
    public const uint ES_AUTOHSCROLL = 0x0080;
    public const uint ES_NUMBER = 0x2000;

    public const uint EM_SETSEL = 0x00B1;
    public const uint EM_SETLIMITTEXT = 0x00C5;
    public const uint EM_SETMARGINS = 0x00D3;
    public const nuint EC_LEFTMARGIN = 0x1;
    public const nuint EC_RIGHTMARGIN = 0x2;

    public const uint BM_CLICK = 0x00F5;

    public const uint BN_CLICKED = 0;
    public const uint BN_SETFOCUS = 6;
    public const uint EN_SETFOCUS = 0x0100;
    public const uint EN_KILLFOCUS = 0x0200;
    public const uint EN_CHANGE = 0x0300;

    public const uint ODS_SELECTED = 0x0001;
    public const uint ODS_DISABLED = 0x0004;
    public const uint ODS_FOCUS = 0x0010;
    public const uint ODS_NOFOCUSRECT = 0x0200;

    /// <summary>TrackPopupMenuEx returns the chosen item instead of posting WM_COMMAND.</summary>
    public const uint TPM_RETURNCMD = 0x0100;

    /// <summary>Tray icon, version 4: chosen with a click (NIN_SELECT), or with Enter or Space (NIN_KEYSELECT).</summary>
    public const uint NIN_SELECT = PInvoke.WM_USER;
    public const uint NIN_KEYSELECT = PInvoke.WM_USER + 1;
}
