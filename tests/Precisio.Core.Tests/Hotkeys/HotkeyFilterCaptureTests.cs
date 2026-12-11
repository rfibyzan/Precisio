using FluentAssertions;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;
using Precisio.Core.Tests.Fakes;

namespace Precisio.Core.Tests.Hotkeys;

/// <summary>The hotkey field in Pengaturan takes keys from the hook, and new hotkeys apply at once.</summary>
public class HotkeyFilterCaptureTests
{
    private static readonly Key F10 = new(0x79);
    private static readonly HotkeyDecision Captured = new(null, Swallow: true, Captured: true);

    private readonly FakeKeyState _keyState = new();

    private HotkeyDecision Physical(HotkeyFilter filter, Key key, bool down)
    {
        HotkeyDecision decision = filter.Handle(new KeyboardEvent(key, down, IsFromPrecisio: false));
        if (!decision.Swallow)
        {
            _keyState.Set(key, down);
        }

        return decision;
    }

    private HotkeyFilter Filter() => new(HotkeyFilter.Defaults, _keyState);

    [Fact]
    public void While_capturing_every_physical_key_goes_to_the_field_and_fires_nothing()
    {
        HotkeyFilter filter = Filter();
        filter.Capturing = true;

        Physical(filter, Keys.F6, down: true).Should().Be(Captured, "F6 is being chosen, not pressed");
        Physical(filter, Keys.F6, down: false).Should().Be(Captured);
        Physical(filter, Keys.A, down: true).Should().Be(Captured, "nor does any other program see it");
        Physical(filter, Keys.A, down: false).Should().Be(Captured);
    }

    [Fact]
    public void A_key_held_when_capturing_ends_stays_swallowed_until_it_is_released()
    {
        HotkeyFilter filter = Filter();
        filter.Capturing = true;
        Physical(filter, Keys.Ctrl, down: true);
        filter.Capturing = false; // The user clicked elsewhere.

        Physical(filter, Keys.Ctrl, down: false).Should().Be(new HotkeyDecision(null, Swallow: true),
            "a release whose press nobody saw would confuse the program in front");
        Physical(filter, Keys.Ctrl, down: true).Should().Be(HotkeyDecision.Pass);
    }

    [Fact]
    public void Input_Precisio_sends_is_never_captured()
    {
        HotkeyFilter filter = Filter();
        filter.Capturing = true;

        filter.Handle(new KeyboardEvent(Keys.A, IsDown: true, IsFromPrecisio: true)).Should().Be(HotkeyDecision.Pass);
    }

    [Fact]
    public void The_emergency_stop_still_works_while_capturing()
    {
        HotkeyFilter filter = Filter();
        filter.EmergencyArmed = true;
        filter.Capturing = true;

        Physical(filter, Keys.Escape, down: true).Should().Be(new HotkeyDecision(HotkeyAction.Emergency, Swallow: true));
    }

    [Fact]
    public void New_bindings_apply_at_once()
    {
        HotkeyFilter filter = Filter();
        filter.SetBindings(HotkeyBindings.Default.With(HotkeyAction.StartStop, KeyChord.Of(F10)).ToDictionary());

        Physical(filter, Keys.F6, down: true).Should().Be(HotkeyDecision.Pass, "F6 is free again");
        Physical(filter, Keys.F6, down: false);
        Physical(filter, F10, down: true).Should().Be(new HotkeyDecision(HotkeyAction.StartStop, Swallow: true));
    }

    [Fact]
    public void A_cleared_hotkey_fires_nothing()
    {
        HotkeyFilter filter = Filter();
        filter.SetBindings(HotkeyBindings.Default.With(HotkeyAction.Play, null).ToDictionary());

        Physical(filter, Keys.F9, down: true).Should().Be(HotkeyDecision.Pass);
    }

    [Fact]
    public void A_new_emergency_key_is_the_one_whose_own_presses_are_recognised()
    {
        HotkeyFilter filter = Filter();
        filter.SetBindings(HotkeyBindings.Default.With(HotkeyAction.Emergency, KeyChord.Of(Keys.Ctrl, F10)).ToDictionary());
        filter.EmergencyArmed = true;

        filter.Handle(new KeyboardEvent(F10, IsDown: true, IsFromPrecisio: true, Time: 1000));

        filter.ShouldHonorRegisteredEmergency(messageTime: 1100).Should().BeFalse("a macro pressed it");
    }
}
