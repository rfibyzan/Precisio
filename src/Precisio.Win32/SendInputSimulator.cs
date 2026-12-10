using System.Runtime.InteropServices;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.Win32;

/// <summary>Sends mouse and keyboard input with <c>SendInput</c>, one call per request.</summary>
public sealed class SendInputSimulator : IMacroInput
{
    /// <summary><c>XBUTTON1</c> and <c>XBUTTON2</c>, the <c>mouseData</c> of an X button event.</summary>
    private const uint XButton1 = 1;
    private const uint XButton2 = 2;

    public void Click(MouseButton button, int clickCount, ScreenPoint? at) =>
        Send(ClickSequence.Build(button, clickCount, Normalize(at)));

    public void MoveTo(ScreenPoint to) => Send(MacroInputSequence.Move(Normalize(to)));

    public void MouseDown(MouseButton button, ScreenPoint? at) =>
        Send(MacroInputSequence.Button(button, down: true, Normalize(at)));

    public void MouseUp(MouseButton button, ScreenPoint? at) =>
        Send(MacroInputSequence.Button(button, down: false, Normalize(at)));

    public void Scroll(ScrollDirection direction, int ticks, ScreenPoint? at) =>
        Send(MacroInputSequence.Scroll(direction, ticks, Normalize(at)));

    public void KeysDown(IReadOnlyList<Key> keys) => Send(MacroInputSequence.KeysDown(keys));

    public void KeysUp(IReadOnlyList<Key> keys) => Send(MacroInputSequence.KeysUp(keys));

    public void PressKeys(KeyChord chord) => Send(MacroInputSequence.Press(chord));

    public void TypeText(string text) => Send(MacroInputSequence.Text(text));

    private static void Send(IReadOnlyList<InputAction> actions)
    {
        if (actions.Count == 0)
        {
            return;
        }

        var inputs = new INPUT[actions.Count];
        for (int i = 0; i < actions.Count; i++)
        {
            inputs[i] = ToInput(actions[i]);
        }

        uint sent = PInvoke.SendInput(inputs, Marshal.SizeOf<INPUT>());
        if (sent != inputs.Length)
        {
            throw new InputInjectionFailedException(
                $"Windows accepted {sent} of {inputs.Length} input events. " +
                "The target window may be running as administrator; run Precisio as administrator to control it.");
        }
    }

    private static NormalizedPoint Normalize(ScreenPoint point) => AbsoluteCoordinates.Normalize(point, GetVirtualScreen());

    private static NormalizedPoint? Normalize(ScreenPoint? point) => point is { } p ? Normalize(p) : null;

    private static VirtualScreen GetVirtualScreen() => new(
        PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN),
        PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN),
        PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN),
        PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN));

    private static INPUT ToInput(InputAction action) => action switch
    {
        MoveTo move => Mouse(
            MOUSE_EVENT_FLAGS.MOUSEEVENTF_MOVE | MOUSE_EVENT_FLAGS.MOUSEEVENTF_ABSOLUTE | MOUSE_EVENT_FLAGS.MOUSEEVENTF_VIRTUALDESK,
            dx: move.Position.X,
            dy: move.Position.Y),
        Press press => Button(press.Button, down: true),
        Release release => Button(release.Button, down: false),
        Wheel wheel => Mouse(
            wheel.Horizontal ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_HWHEEL : MOUSE_EVENT_FLAGS.MOUSEEVENTF_WHEEL,
            data: unchecked((uint)wheel.Delta)),
        KeyDown down => VirtualKey(down.Key, up: false),
        KeyUp up => VirtualKey(up.Key, up: true),
        CharDown down => Unicode(down.CodeUnit, up: false),
        CharUp up => Unicode(up.CodeUnit, up: true),
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    private static INPUT Button(MouseButton button, bool down) => button switch
    {
        MouseButton.Left => Mouse(down ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTDOWN : MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTUP),
        MouseButton.Right => Mouse(down ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTDOWN : MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTUP),
        MouseButton.Middle => Mouse(down ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_MIDDLEDOWN : MOUSE_EVENT_FLAGS.MOUSEEVENTF_MIDDLEUP),
        MouseButton.X1 => Mouse(down ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_XDOWN : MOUSE_EVENT_FLAGS.MOUSEEVENTF_XUP, data: XButton1),
        MouseButton.X2 => Mouse(down ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_XDOWN : MOUSE_EVENT_FLAGS.MOUSEEVENTF_XUP, data: XButton2),
        _ => throw new ArgumentOutOfRangeException(nameof(button)),
    };

    private static INPUT Mouse(MOUSE_EVENT_FLAGS flags, int dx = 0, int dy = 0, uint data = 0) => new()
    {
        type = INPUT_TYPE.INPUT_MOUSE,
        Anonymous =
        {
            mi = new MOUSEINPUT { dx = dx, dy = dy, mouseData = data, dwFlags = flags, dwExtraInfo = InputTag.Value },
        },
    };

    private static INPUT VirtualKey(Key key, bool up)
    {
        KEYBD_EVENT_FLAGS flags = default;
        if (up)
        {
            flags |= KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP;
        }

        if (key.IsExtended)
        {
            flags |= KEYBD_EVENT_FLAGS.KEYEVENTF_EXTENDEDKEY;
        }

        return Keyboard(new KEYBDINPUT
        {
            wVk = (VIRTUAL_KEY)key.VirtualKey,
            wScan = (ushort)PInvoke.MapVirtualKey(key.VirtualKey, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_VSC),
            dwFlags = flags,
        });
    }

    private static INPUT Unicode(char codeUnit, bool up) => Keyboard(new KEYBDINPUT
    {
        wScan = codeUnit,
        dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_UNICODE | (up ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : 0),
    });

    private static INPUT Keyboard(KEYBDINPUT keyboard)
    {
        keyboard.dwExtraInfo = InputTag.Value;
        return new INPUT { type = INPUT_TYPE.INPUT_KEYBOARD, Anonymous = { ki = keyboard } };
    }
}
