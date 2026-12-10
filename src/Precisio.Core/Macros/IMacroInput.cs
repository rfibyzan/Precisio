using Precisio.Core.Input;

namespace Precisio.Core.Macros;

/// <summary>Everything a macro can do to the mouse and keyboard. Each call is sent as one uninterrupted batch.</summary>
/// <remarks>Implementations throw <see cref="InputInjectionFailedException"/> when Windows rejects the input.</remarks>
public interface IMacroInput : IInputSimulator
{
    void MoveTo(ScreenPoint to);

    /// <param name="at">Where to press, or <c>null</c> for wherever the cursor is.</param>
    void MouseDown(MouseButton button, ScreenPoint? at);

    void MouseUp(MouseButton button, ScreenPoint? at);

    void Scroll(ScrollDirection direction, int ticks, ScreenPoint? at);

    /// <summary>Presses <paramref name="keys"/> down in the given order.</summary>
    void KeysDown(IReadOnlyList<Key> keys);

    /// <summary>Releases <paramref name="keys"/> in the given order.</summary>
    void KeysUp(IReadOnlyList<Key> keys);

    /// <summary>Presses the chord's keys in order, then releases them in reverse.</summary>
    void PressKeys(KeyChord chord);

    /// <summary>Types <paramref name="text"/> as Unicode characters.</summary>
    void TypeText(string text);
}
