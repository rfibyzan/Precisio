using FluentAssertions;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Hotkeys;

public class HotkeyFilterTests
{
    private static readonly Key LCtrl = new(0xA2);
    private static readonly Key LShift = new(0xA0);

    private readonly FakeKeyState _keyState = new();

    private static HotkeyDecision Fired(HotkeyAction action) => new(action, Swallow: true);

    private static readonly HotkeyDecision Swallowed = new(null, Swallow: true);

    private HotkeyFilter Filter(IReadOnlyDictionary<HotkeyAction, KeyChord>? bindings = null) =>
        new(bindings ?? HotkeyFilter.Defaults, _keyState);

    /// <summary>
    /// A key event from the physical keyboard. Like Windows, the key state changes only after the hook has run,
    /// and not at all for an event the hook swallowed.
    /// </summary>
    private HotkeyDecision Physical(HotkeyFilter filter, Key key, bool down)
    {
        HotkeyDecision decision = filter.Handle(new KeyboardEvent(key, down, IsFromPrecisio: false));
        if (!decision.Swallow)
        {
            _keyState.Set(key, down);
        }

        return decision;
    }

    /// <summary>A key event Precisio sent itself, at <paramref name="time"/> (milliseconds, the hook's clock).</summary>
    private HotkeyDecision Injected(HotkeyFilter filter, Key key, bool down, uint time = 0)
    {
        HotkeyDecision decision = filter.Handle(new KeyboardEvent(key, down, IsFromPrecisio: true, time));
        _keyState.Set(key, down);
        return decision;
    }

    [Fact]
    public void Registered_emergency_counts_when_the_hook_missed_the_press()
    {
        // An elevated window in front hides the press from the hook, but RegisterHotKey still sees it.
        HotkeyFilter filter = Filter();
        filter.EmergencyArmed = true;

        filter.ShouldHonorRegisteredEmergency(messageTime: 5000).Should().BeTrue();
    }

    [Fact]
    public void Registered_emergency_is_ignored_while_disarmed()
    {
        Filter().ShouldHonorRegisteredEmergency(messageTime: 5000).Should().BeFalse();
    }

    [Fact]
    public void Registered_emergency_from_Precisio_own_press_is_ignored()
    {
        HotkeyFilter filter = Filter();
        filter.EmergencyArmed = true;

        Injected(filter, Keys.Escape, down: true, time: 1000);
        Injected(filter, Keys.Escape, down: false, time: 1010);

        filter.ShouldHonorRegisteredEmergency(messageTime: 1000).Should().BeFalse("the macro pressed Esc");
        filter.ShouldHonorRegisteredEmergency(messageTime: 1250).Should().BeFalse("still the same press");
        filter.ShouldHonorRegisteredEmergency(messageTime: 1400).Should().BeTrue("a later press the hook never saw");
    }

    [Fact]
    public void Own_press_is_recognised_across_the_tick_wraparound()
    {
        HotkeyFilter filter = Filter();
        filter.EmergencyArmed = true;

        Injected(filter, Keys.Escape, down: true, time: uint.MaxValue - 10);

        filter.ShouldHonorRegisteredEmergency(messageTime: 5).Should().BeFalse();
    }

    [Fact]
    public void Own_presses_of_other_keys_do_not_block_the_registered_emergency()
    {
        HotkeyFilter filter = Filter();
        filter.EmergencyArmed = true;

        Injected(filter, Keys.F6, down: true, time: 1000);

        filter.ShouldHonorRegisteredEmergency(messageTime: 1000).Should().BeTrue();
    }

    [Fact]
    public void Bound_key_fires_once_and_is_swallowed()
    {
        HotkeyFilter filter = Filter();

        Physical(filter, Keys.F6, down: true).Should().Be(Fired(HotkeyAction.StartStop));
        Physical(filter, Keys.F6, down: true).Should().Be(Swallowed, "auto-repeat does not fire again");
        Physical(filter, Keys.F6, down: false).Should().Be(Swallowed);
        Physical(filter, Keys.F6, down: true).Should().Be(Fired(HotkeyAction.StartStop), "a new press fires again");
    }

    [Fact]
    public void Unbound_keys_pass()
    {
        HotkeyFilter filter = Filter();

        Physical(filter, Keys.A, down: true).Should().Be(HotkeyDecision.Pass);
        Physical(filter, Keys.A, down: false).Should().Be(HotkeyDecision.Pass);
    }

    [Fact]
    public void Input_from_Precisio_is_ignored()
    {
        HotkeyFilter filter = Filter();

        Injected(filter, Keys.F6, down: true).Should().Be(HotkeyDecision.Pass);
        Injected(filter, Keys.F6, down: false).Should().Be(HotkeyDecision.Pass);
        Physical(filter, Keys.F6, down: true).Should().Be(Fired(HotkeyAction.StartStop));
    }

    [Fact]
    public void Emergency_only_while_armed()
    {
        HotkeyFilter filter = Filter();

        Physical(filter, Keys.Escape, down: true).Should().Be(HotkeyDecision.Pass);
        Physical(filter, Keys.Escape, down: false).Should().Be(HotkeyDecision.Pass);

        filter.EmergencyArmed = true;
        Physical(filter, Keys.Escape, down: true).Should().Be(Fired(HotkeyAction.Emergency));

        filter.EmergencyArmed = false;
        Physical(filter, Keys.Escape, down: false).Should().Be(Swallowed, "its down was swallowed, so its up must be too");
    }

    [Fact]
    public void Emergency_fires_while_Precisio_holds_shift()
    {
        HotkeyFilter filter = Filter();
        filter.EmergencyArmed = true;

        Injected(filter, LShift, down: true);

        Physical(filter, Keys.Escape, down: true).Should().Be(Fired(HotkeyAction.Emergency));
    }

    [Fact]
    public void Emergency_ignores_extra_physical_modifiers()
    {
        HotkeyFilter filter = Filter();
        filter.EmergencyArmed = true;

        Physical(filter, LCtrl, down: true).Should().Be(HotkeyDecision.Pass);

        Physical(filter, Keys.Escape, down: true).Should().Be(Fired(HotkeyAction.Emergency));
    }

    [Fact]
    public void Other_hotkeys_need_exact_modifiers()
    {
        HotkeyFilter plain = Filter();
        Physical(plain, LCtrl, down: true);
        Physical(plain, Keys.F6, down: true).Should().Be(HotkeyDecision.Pass, "Ctrl+F6 is not F6");
        Physical(plain, Keys.F6, down: false).Should().Be(HotkeyDecision.Pass);
        Physical(plain, LCtrl, down: false);

        HotkeyFilter withCtrl = Filter(new Dictionary<HotkeyAction, KeyChord>
        {
            [HotkeyAction.StartStop] = KeyChord.Of(Keys.Ctrl, Keys.F6),
        });
        Physical(withCtrl, Keys.F6, down: true).Should().Be(HotkeyDecision.Pass, "F6 alone is not Ctrl+F6");
        Physical(withCtrl, Keys.F6, down: false);
        Physical(withCtrl, LCtrl, down: true);
        Physical(withCtrl, Keys.F6, down: true).Should().Be(Fired(HotkeyAction.StartStop), "left Ctrl counts as Ctrl");
    }

    [Fact]
    public void Stale_modifiers_are_forgotten()
    {
        HotkeyFilter filter = Filter();
        Physical(filter, LCtrl, down: true);

        // The key-up went to the secure desktop (Ctrl+Alt+Del), so the hook never saw it.
        _keyState.Set(LCtrl, down: false);

        Physical(filter, Keys.F6, down: true).Should().Be(Fired(HotkeyAction.StartStop));
    }

    [Fact]
    public void Missed_release_of_a_fired_key_costs_only_the_next_press()
    {
        HotkeyFilter filter = Filter();
        Physical(filter, Keys.F6, down: true).Should().Be(Fired(HotkeyAction.StartStop));

        // F6 was released on the secure desktop, so the hook never saw it go up. Windows never saw it go down either.
        Physical(filter, Keys.F6, down: true).Should().Be(Swallowed, "indistinguishable from an auto-repeat");
        Physical(filter, Keys.F6, down: false).Should().Be(Swallowed);

        Physical(filter, Keys.F6, down: true).Should().Be(Fired(HotkeyAction.StartStop));
    }

    [Fact]
    public void Missing_bindings_are_inactive()
    {
        HotkeyFilter filter = Filter(new Dictionary<HotkeyAction, KeyChord>
        {
            [HotkeyAction.StartStop] = KeyChord.Of(Keys.F6),
        });

        Physical(filter, Keys.F8, down: true).Should().Be(HotkeyDecision.Pass);
    }

    [Fact]
    public void Defaults_are_F6_F8_F9_Esc()
    {
        HotkeyFilter.Defaults.Should().BeEquivalentTo(new Dictionary<HotkeyAction, KeyChord>
        {
            [HotkeyAction.StartStop] = KeyChord.Of(Keys.F6),
            [HotkeyAction.Record] = KeyChord.Of(Keys.F8),
            [HotkeyAction.Play] = KeyChord.Of(Keys.F9),
            [HotkeyAction.Emergency] = KeyChord.Of(Keys.Escape),
        });
    }

    private sealed class FakeKeyState : IKeyState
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
}
