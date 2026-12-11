using Precisio.Core.Hotkeys;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Fakes;

/// <summary>The Windows key state, set by the test the way Windows would after the hook ran.</summary>
internal sealed class FakeKeyState : IKeyState
{
    private readonly HashSet<ushort> _down = [];

    public void Set(Key key, bool down)
    {
        if (down)
        {
            _down.Add(key.VirtualKey);
        }
        else
        {
            _down.Remove(key.VirtualKey);
        }
    }

    public bool IsDown(Key key) => _down.Contains(key.VirtualKey);
}