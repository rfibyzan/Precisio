namespace Precisio.Core.Input;

/// <summary>A point in physical screen pixels, in virtual-screen coordinates.</summary>
public readonly record struct ScreenPoint(int X, int Y);

/// <summary>Bounds of the virtual screen (all monitors) in physical pixels.</summary>
public readonly record struct VirtualScreen(int Left, int Top, int Width, int Height);

/// <summary>A point in the 0..65535 space that absolute <c>SendInput</c> mouse input uses.</summary>
public readonly record struct NormalizedPoint(int X, int Y);
