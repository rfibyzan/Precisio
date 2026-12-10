namespace Precisio.Core.Input;

public enum MouseButton
{
    Left,
    Right,
    Middle,
    X1,
    X2,
}

/// <summary>One step of synthesized input, mapped one-to-one onto a <c>SendInput</c> entry.</summary>
public abstract record InputAction;

public sealed record MoveTo(NormalizedPoint Position) : InputAction;

public sealed record Press(MouseButton Button) : InputAction;

public sealed record Release(MouseButton Button) : InputAction;

/// <summary>One wheel notch. Positive is up (vertical) or right (horizontal).</summary>
public sealed record Wheel(bool Horizontal, int Delta) : InputAction;

public sealed record KeyDown(Key Key) : InputAction;

public sealed record KeyUp(Key Key) : InputAction;

/// <summary>A UTF-16 code unit sent as a Unicode character, independent of the keyboard layout.</summary>
public sealed record CharDown(char CodeUnit) : InputAction;

public sealed record CharUp(char CodeUnit) : InputAction;
