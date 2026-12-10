using Precisio.Core.Input;

namespace Precisio.Core.Macros;

/// <summary>
/// Turns each <see cref="IMacroInput"/> call into the input actions sent for it, in order, as one batch.
/// </summary>
public static class MacroInputSequence
{
    /// <summary>One wheel notch (<c>WHEEL_DELTA</c>).</summary>
    public const int WheelDelta = 120;

    private static readonly Key Enter = new(0x0D);
    private static readonly Key Tab = new(0x09);

    public static IReadOnlyList<InputAction> Move(NormalizedPoint to) => [new MoveTo(to)];

    public static IReadOnlyList<InputAction> Button(MouseButton button, bool down, NormalizedPoint? at)
    {
        InputAction action = down ? new Press(button) : new Release(button);
        return at is { } position ? [new MoveTo(position), action] : [action];
    }

    public static IReadOnlyList<InputAction> Scroll(ScrollDirection direction, int ticks, NormalizedPoint? at)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ticks, 1);

        var notch = direction switch
        {
            ScrollDirection.Up => new Wheel(false, WheelDelta),
            ScrollDirection.Down => new Wheel(false, -WheelDelta),
            ScrollDirection.Right => new Wheel(true, WheelDelta),
            ScrollDirection.Left => new Wheel(true, -WheelDelta),
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };

        var actions = new List<InputAction>(ticks + 1);
        if (at is { } position)
        {
            actions.Add(new MoveTo(position));
        }

        for (int i = 0; i < ticks; i++)
        {
            actions.Add(notch);
        }

        return actions;
    }

    public static IReadOnlyList<InputAction> KeysDown(IReadOnlyList<Key> keys) => keys.Select(k => (InputAction)new KeyDown(k)).ToArray();

    public static IReadOnlyList<InputAction> KeysUp(IReadOnlyList<Key> keys) => keys.Select(k => (InputAction)new KeyUp(k)).ToArray();

    /// <summary>Presses the chord's keys in order, then releases them in reverse.</summary>
    public static IReadOnlyList<InputAction> Press(KeyChord chord)
    {
        IReadOnlyList<Key> keys = chord.Keys;
        var actions = new List<InputAction>(keys.Count * 2);
        actions.AddRange(KeysDown(keys));
        for (int i = keys.Count - 1; i >= 0; i--)
        {
            actions.Add(new KeyUp(keys[i]));
        }

        return actions;
    }

    /// <summary>
    /// Sends every UTF-16 code unit as a Unicode character. Line breaks (<c>\r\n</c>, <c>\n</c>, <c>\r</c>) and
    /// tabs are sent as the Enter and Tab keys instead, because many programs ignore them as characters.
    /// </summary>
    public static IReadOnlyList<InputAction> Text(string text)
    {
        var actions = new List<InputAction>(text.Length * 2);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case '\r':
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    AddKey(actions, Enter);
                    break;
                case '\n':
                    AddKey(actions, Enter);
                    break;
                case '\t':
                    AddKey(actions, Tab);
                    break;
                default:
                    actions.Add(new CharDown(c));
                    actions.Add(new CharUp(c));
                    break;
            }
        }

        return actions;
    }

    private static void AddKey(List<InputAction> actions, Key key)
    {
        actions.Add(new KeyDown(key));
        actions.Add(new KeyUp(key));
    }
}
