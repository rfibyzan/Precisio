using Windows.Win32;
using Windows.Win32.Foundation;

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

    /// <summary>Filled with the secondary colour: the editor's Simpan.</summary>
    Secondary,

    /// <summary>No fill or border; red text when <see cref="OwnerButton.Danger"/> (Hapus).</summary>
    Ghost,
    Outline,
}

/// <summary>A native BUTTON with <c>BS_OWNERDRAW</c>: Windows handles focus, keys and accessibility; we paint it.</summary>
internal sealed unsafe class OwnerButton(HWND hwnd, int id, ButtonKind kind, string text)
{
    public HWND Hwnd { get; } = hwnd;

    public int Id { get; } = id;

    public ButtonKind Kind { get; } = kind;

    public string Text { get; set; } = text;

    /// <summary>Where <see cref="Text"/> comes from, read again by <see cref="Relabel"/> when the language changes.</summary>
    public Func<string>? Label { get; init; }

    /// <summary>The name screen readers hear, when it is not <see cref="Text"/> (a segment named with its group).</summary>
    public Func<string>? AccessibleName { get; init; }

    /// <summary>Keyboard shortcut shown after the label, such as "F6".</summary>
    public string? Hint { get; set; }

    /// <summary>Selected tab, chosen radio or ticked checkbox.</summary>
    public bool Checked { get; set; }

    /// <summary>The tab this control belongs to, or <c>null</c> for one shown on every tab.</summary>
    public Page? Page { get; init; }

    /// <summary>Draw a primary button in the destructive colour (Stop).</summary>
    public bool Danger { get; set; }

    /// <summary>Reads <see cref="Label"/> and <see cref="AccessibleName"/> again, after the language changed.</summary>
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
    public HWND Edit { get; } = edit;

    public int Id { get; } = id;

    /// <summary>Which form field this is: an <c>AutoClickerField</c> or a <c>PlaybackField</c>.</summary>
    public Enum Field { get; } = field;

    /// <summary>The tab this control belongs to, or <c>null</c> for one shown on every tab.</summary>
    public Page? Page { get; init; }

    /// <summary>What the field is called in error messages, in the language shown now.</summary>
    public string Name => name();

    public string? Suffix => suffix?.Invoke();

    /// <summary>Text painted inside the frame before the value, such as "X".</summary>
    public string? Prefix { get; init; }

    /// <summary>The hidden STATIC screen readers take the field's name from, if it has one.</summary>
    public HWND NameLabel { get; init; }

    /// <summary>Writes the name into <see cref="NameLabel"/> again, after the language changed.</summary>
    public void Relabel()
    {
        if (!NameLabel.IsNull)
        {
            PInvoke.SetWindowText(NameLabel, Name);
        }
    }

    /// <summary>The painted frame, in the main window's client coordinates.</summary>
    public RECT Frame { get; set; }

    public bool HasError { get; set; }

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
