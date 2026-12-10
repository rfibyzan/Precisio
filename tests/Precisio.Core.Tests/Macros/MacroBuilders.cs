using System.Collections.Immutable;
using Precisio.Core.Input;
using Precisio.Core.Macros;

namespace Precisio.Core.Tests.Macros;

/// <summary>Short constructors for macro tests. Durations are milliseconds.</summary>
public static class MacroBuilders
{
    public static long Us(double milliseconds) => (long)Math.Round(milliseconds * 1000);

    public static TimeSpan Ms(double milliseconds) => TimeSpan.FromTicks((long)Math.Round(milliseconds * TimeSpan.TicksPerMillisecond));

    public static ScreenPoint At(int x, int y) => new(x, y);

    public static StepPath Path(params int[] indices) => new(ImmutableArray.Create(indices));

    public static PlaybackPosition Pos(int iteration, params int[] path) => new(iteration, Path(path));

    public static Macro Macro(params MacroStep[] steps) => new(StepList.Of(steps));

    public static WaitStep Wait(double milliseconds) => new(Us(milliseconds));

    public static KeyStep Press(params Key[] keys) => new(KeyChord.Of(keys), KeyAction.Press);

    public static KeyStep Down(Key key) => new(KeyChord.Of(key), KeyAction.Down);

    public static KeyStep Up(Key key) => new(KeyChord.Of(key), KeyAction.Up);

    public static KeyStep Key(KeyAction action, params Key[] keys) => new(KeyChord.Of(keys), action);

    public static ClickStep Click(MouseButton button, int count, ScreenPoint? at) => new(button, count, at);

    public static MouseButtonStep MouseDown(MouseButton button, ScreenPoint? at) => new(button, ButtonAction.Down, at);

    public static MouseButtonStep MouseUp(MouseButton button, ScreenPoint? at) => new(button, ButtonAction.Up, at);

    public static ScrollStep Scroll(ScrollDirection direction, int ticks, ScreenPoint? at) => new(direction, ticks, at);

    public static MoveStep Move(ScreenPoint to) => new(to);

    public static TypeTextStep Type(string text) => new(text);

    public static HoldForStep HoldFor(KeyChord chord, double milliseconds) => new(new HeldKeys(chord), Us(milliseconds));

    public static HoldForStep HoldForMouse(MouseButton button, ScreenPoint? at, double milliseconds) =>
        new(new HeldMouseButton(button, at), Us(milliseconds));

    public static HoldWhileStep HoldWhile(Key key, params MacroStep[] steps) =>
        new(new HeldKeys(KeyChord.Of(key)), StepList.Of(steps));

    public static HoldWhileStep HoldWhile(MouseButton button, ScreenPoint? at, params MacroStep[] steps) =>
        new(new HeldMouseButton(button, at), StepList.Of(steps));

    public static RepeatStep Repeat(int count, params MacroStep[] steps) => new(count, StepList.Of(steps));

    public static RepeatStep Forever(params MacroStep[] steps) => new(null, StepList.Of(steps));
}
