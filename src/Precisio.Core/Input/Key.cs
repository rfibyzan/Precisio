using System.Globalization;

namespace Precisio.Core.Input;

/// <summary>A keyboard key, identified by its Windows virtual-key code.</summary>
/// <remarks>
/// Names are stable and human-readable ("Ctrl", "NumPad5", "Quote"): macro files store keys by name. A key without
/// a name of its own is called "Vk" plus two hex digits ("Vk7E"), so every key a recording meets survives a save.
/// </remarks>
public readonly record struct Key(ushort VirtualKey)
{
    private static readonly string?[] s_names = BuildNames();
    private static readonly Dictionary<string, ushort> s_byName = BuildLookup();

    public string Name => VirtualKey < s_names.Length && s_names[VirtualKey] is { } name
        ? name
        : "Vk" + VirtualKey.ToString("X2", CultureInfo.InvariantCulture);

    public bool IsModifier => ModifierGroup < 4;

    /// <summary>Needs <c>KEYEVENTF_EXTENDEDKEY</c> when sent, or Windows takes it for its numeric-keypad twin.</summary>
    public bool IsExtended => VirtualKey is 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28
        or 0x2C or 0x2D or 0x2E or 0x5B or 0x5C or 0x5D or 0x6F or 0x90 or 0xA3 or 0xA5;

    /// <summary>Order of a key in a chord: Ctrl, Shift, Alt, Win, then everything else (4).</summary>
    internal int ModifierGroup => VirtualKey switch
    {
        0x11 or 0xA2 or 0xA3 => 0,
        0x10 or 0xA0 or 0xA1 => 1,
        0x12 or 0xA4 or 0xA5 => 2,
        0x5B or 0x5C => 3,
        _ => 4,
    };

    public override string ToString() => Name;

    /// <summary>Parses a key name, ignoring case.</summary>
    public static bool TryParse(string name, out Key key)
    {
        key = default;
        if (s_byName.TryGetValue(name, out ushort named))
        {
            key = new Key(named);
            return true;
        }

        // "Vk" plus 2 to 4 hex digits: every name Name can produce, for any 16-bit code a recording may contain.
        if (name.Length is >= 4 and <= 6 && name.StartsWith("Vk", StringComparison.OrdinalIgnoreCase)
            && ushort.TryParse(name.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code))
        {
            key = new Key(code);
            return true;
        }

        return false;
    }

    private static string?[] BuildNames()
    {
        var names = new string?[256];
        for (int i = 0; i < 26; i++)
        {
            names[0x41 + i] = ((char)('A' + i)).ToString();
        }

        for (int i = 0; i < 10; i++)
        {
            names[0x30 + i] = i.ToString(CultureInfo.InvariantCulture);
            names[0x60 + i] = "NumPad" + i.ToString(CultureInfo.InvariantCulture);
        }

        for (int i = 0; i < 24; i++)
        {
            names[0x70 + i] = "F" + (i + 1).ToString(CultureInfo.InvariantCulture);
        }

        (int Code, string Name)[] named =
        [
            (0x08, "Backspace"), (0x09, "Tab"), (0x0D, "Enter"), (0x10, "Shift"), (0x11, "Ctrl"), (0x12, "Alt"),
            (0x13, "Pause"), (0x14, "CapsLock"), (0x1B, "Esc"), (0x20, "Space"), (0x21, "PageUp"), (0x22, "PageDown"),
            (0x23, "End"), (0x24, "Home"), (0x25, "Left"), (0x26, "Up"), (0x27, "Right"), (0x28, "Down"),
            (0x2C, "PrintScreen"), (0x2D, "Insert"), (0x2E, "Delete"), (0x5B, "Win"), (0x5C, "RightWin"), (0x5D, "Menu"),
            (0x6A, "Multiply"), (0x6B, "Add"), (0x6D, "Subtract"), (0x6E, "Decimal"), (0x6F, "Divide"),
            (0x90, "NumLock"), (0x91, "ScrollLock"),
            (0xA0, "LeftShift"), (0xA1, "RightShift"), (0xA2, "LeftCtrl"), (0xA3, "RightCtrl"), (0xA4, "LeftAlt"), (0xA5, "RightAlt"),
            (0xBA, "Semicolon"), (0xBB, "Equals"), (0xBC, "Comma"), (0xBD, "Minus"), (0xBE, "Period"), (0xBF, "Slash"),
            (0xC0, "Backquote"), (0xDB, "LeftBracket"), (0xDC, "Backslash"), (0xDD, "RightBracket"), (0xDE, "Quote"),
        ];
        foreach ((int code, string name) in named)
        {
            names[code] = name;
        }

        return names;
    }

    private static Dictionary<string, ushort> BuildLookup()
    {
        var lookup = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);
        for (int code = 0; code < s_names.Length; code++)
        {
            if (s_names[code] is { } name)
            {
                lookup.Add(name, (ushort)code);
            }
        }

        return lookup;
    }
}

/// <summary>Keys referred to by name in code.</summary>
public static class Keys
{
    public static readonly Key Shift = new(0x10);
    public static readonly Key Ctrl = new(0x11);
    public static readonly Key Alt = new(0x12);
    public static readonly Key Win = new(0x5B);
    public static readonly Key Escape = new(0x1B);
    public static readonly Key A = new(0x41);
    public static readonly Key B = new(0x42);
    public static readonly Key C = new(0x43);
    public static readonly Key F = new(0x46);
    public static readonly Key S = new(0x53);
    public static readonly Key W = new(0x57);
    public static readonly Key F6 = new(0x75);
    public static readonly Key F8 = new(0x77);
    public static readonly Key F9 = new(0x78);
}
