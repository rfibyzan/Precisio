namespace Precisio.Core.Input;

public interface IInputSimulator
{
    /// <summary>
    /// Clicks <paramref name="button"/> <paramref name="clickCount"/> times as one uninterrupted batch.
    /// </summary>
    /// <param name="at">Where to click, or <c>null</c> for the current cursor position.</param>
    /// <exception cref="InputInjectionFailedException">Windows rejected the input.</exception>
    void Click(MouseButton button, int clickCount, ScreenPoint? at);
}

/// <summary>
/// Thrown when Windows does not accept synthesized input, most often because the target window runs
/// with higher integrity (as administrator) than Precisio (UIPI).
/// </summary>
public sealed class InputInjectionFailedException(string message) : Exception(message);

public static class InputTag
{
    /// <summary>
    /// Stamped into <c>dwExtraInfo</c> of every input Precisio sends, so the recorder can ignore it. ASCII "PREC".
    /// </summary>
    public const uint Value = 0x5052_4543;
}
