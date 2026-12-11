using FluentAssertions;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Hotkeys;

public class HotkeyBindingsTests
{
    private static readonly Key Space = new(0x20);
    private static readonly Key Enter = new(0x0D);
    private static readonly Key Digit5 = new(0x35);
    private static readonly Key Left = new(0x25);
    private static readonly Key F10 = new(0x79);
    private static readonly Key Pause = new(0x13);
    private static readonly Key LeftCtrl = new(0xA2);
    private static readonly Key RightCtrl = new(0xA3);
    private static readonly Key LeftShift = new(0xA0);

    private static KeyChord Chord(params Key[] keys) => KeyChord.Of(keys);

    [Fact]
    public void The_defaults_are_F6_F8_F9_and_Esc()
    {
        HotkeyBindings.Default.Should().Be(new HotkeyBindings(
            Chord(Keys.F6), Chord(Keys.F8), Chord(Keys.F9), Chord(Keys.Escape)));
        HotkeyFilter.Defaults.Should().BeEquivalentTo(HotkeyBindings.Default.ToDictionary());
    }

    [Fact]
    public void An_action_can_be_read_and_replaced()
    {
        HotkeyBindings changed = HotkeyBindings.Default.With(HotkeyAction.Play, Chord(Keys.Ctrl, Keys.F9));

        changed[HotkeyAction.Play].Should().Be(Chord(Keys.Ctrl, Keys.F9));
        changed[HotkeyAction.StartStop].Should().Be(Chord(Keys.F6));
        HotkeyBindings.Default[HotkeyAction.Play].Should().Be(Chord(Keys.F9), "With returns a copy");
    }

    [Fact]
    public void A_hotkey_other_than_the_emergency_stop_can_be_cleared()
    {
        HotkeyBindings cleared = HotkeyBindings.Default.With(HotkeyAction.Record, null);

        cleared.Record.Should().BeNull();
        cleared.ToDictionary().Keys.Should().BeEquivalentTo([HotkeyAction.StartStop, HotkeyAction.Play, HotkeyAction.Emergency]);
    }

    [Fact]
    public void The_emergency_stop_cannot_be_cleared()
    {
        Action clear = () => HotkeyBindings.Default.With(HotkeyAction.Emergency, null);

        clear.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void The_defaults_do_not_conflict()
    {
        HotkeyBindings.Default.Conflicts().Should().BeEmpty();
    }

    [Fact]
    public void Two_actions_on_the_same_chord_conflict()
    {
        HotkeyBindings same = HotkeyBindings.Default.With(HotkeyAction.Play, Chord(Keys.F6));

        same.Conflicts().Should().BeEquivalentTo([HotkeyAction.StartStop, HotkeyAction.Play]);
    }

    [Fact]
    public void Each_action_names_the_actions_it_clashes_with()
    {
        HotkeyBindings bindings = HotkeyBindings.Default
            .With(HotkeyAction.Record, KeyChord.Of(Keys.F6))
            .With(HotkeyAction.Play, KeyChord.Of(Keys.Ctrl, Keys.Escape));

        bindings.ConflictsOf(HotkeyAction.StartStop).Should().Equal(HotkeyAction.Record);
        bindings.ConflictsOf(HotkeyAction.Record).Should().Equal(HotkeyAction.StartStop);
        bindings.ConflictsOf(HotkeyAction.Play).Should().Equal(HotkeyAction.Emergency);
        bindings.ConflictsOf(HotkeyAction.Emergency).Should().Equal(HotkeyAction.Play);
        HotkeyBindings.Default.ConflictsOf(HotkeyAction.Play).Should().BeEmpty();
    }

    [Fact]
    public void Left_and_right_modifiers_count_as_the_same_modifier()
    {
        // The filter matches modifier groups, so LeftCtrl+F10 and RightCtrl+F10 fire on the same presses.
        HotkeyBindings same = HotkeyBindings.Default
            .With(HotkeyAction.StartStop, Chord(LeftCtrl, F10))
            .With(HotkeyAction.Record, Chord(RightCtrl, F10));

        same.Conflicts().Should().BeEquivalentTo([HotkeyAction.StartStop, HotkeyAction.Record]);
    }

    [Fact]
    public void Different_modifiers_on_one_key_do_not_conflict()
    {
        HotkeyBindings different = HotkeyBindings.Default
            .With(HotkeyAction.StartStop, Chord(F10))
            .With(HotkeyAction.Record, Chord(Keys.Ctrl, F10));

        different.Conflicts().Should().BeEmpty();
    }

    [Fact]
    public void The_emergency_stop_conflicts_with_any_chord_it_would_also_fire_on()
    {
        // The emergency stop fires whatever else is held, so Esc also takes Ctrl+Esc while something runs.
        HotkeyBindings overlapping = HotkeyBindings.Default.With(HotkeyAction.StartStop, Chord(Keys.Ctrl, Keys.Escape));

        overlapping.Conflicts().Should().BeEquivalentTo([HotkeyAction.StartStop, HotkeyAction.Emergency]);
    }

    [Fact]
    public void A_chord_with_fewer_modifiers_than_the_emergency_stop_does_not_conflict_with_it()
    {
        HotkeyBindings bindings = HotkeyBindings.Default
            .With(HotkeyAction.Emergency, Chord(Keys.Ctrl, Keys.Escape))
            .With(HotkeyAction.StartStop, Chord(Keys.Escape));

        bindings.Conflicts().Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(TypingChords))]
    public void Typing_keys_without_a_modifier_block_typing(KeyChord chord)
    {
        HotkeyBindings.BlocksTyping(chord).Should().BeTrue();
    }

    public static TheoryData<KeyChord> TypingChords() => new()
    {
        Chord(Keys.A), Chord(Digit5), Chord(Space), Chord(Enter), Chord(Left), Chord(Keys.Escape),
        Chord(new Key(0xBC)), // comma
        Chord(new Key(0x65)), // NumPad5
        Chord(LeftCtrl), // a modifier alone: every Ctrl shortcut would lose its Ctrl
        Chord(LeftCtrl, LeftShift),
    };

    [Theory]
    [MemberData(nameof(HarmlessChords))]
    public void Function_keys_and_chords_with_a_modifier_do_not_block_typing(KeyChord chord)
    {
        HotkeyBindings.BlocksTyping(chord).Should().BeFalse();
    }

    public static TheoryData<KeyChord> HarmlessChords() => new()
    {
        Chord(Keys.F6), Chord(F10), Chord(Pause), Chord(Keys.Ctrl, Keys.A), Chord(Keys.Alt, Space),
        Chord(LeftShift, Keys.F6),
    };

    [Fact]
    public void A_captured_chord_keeps_its_modifiers_and_the_last_other_key()
    {
        // The filter fires on one main key; A+B would act as B, so the field keeps what it means.
        HotkeyBindings.ForHotkey(Chord(Keys.Ctrl, Keys.A, Keys.B)).Should().Be(Chord(Keys.Ctrl, Keys.B));
        HotkeyBindings.ForHotkey(Chord(Keys.F6)).Should().Be(Chord(Keys.F6));
        HotkeyBindings.ForHotkey(Chord(LeftCtrl, LeftShift)).Should().Be(Chord(LeftCtrl, LeftShift));
    }

    [Fact]
    public void A_captured_hotkey_names_its_modifiers_without_a_side()
    {
        // The hook reports LeftCtrl or RightCtrl; as a hotkey either side works, so it reads "Ctrl+F6".
        Key rightShift = new(0xA1);
        Key rightWin = new(0x5C);
        Key rightCtrl = new(0xA3);

        HotkeyBindings.ForHotkey(Chord(LeftCtrl, rightShift, rightWin, Keys.F6)).ToString().Should().Be("Ctrl+Shift+Win+F6");
        HotkeyBindings.ForHotkey(Chord(LeftCtrl, rightCtrl, Keys.F6)).ToString().Should().Be("Ctrl+F6");
    }

    [Theory]
    [InlineData(new ushort[] { 0x1B }, 0u)]
    [InlineData(new ushort[] { 0x11, 0x1B }, 2u)] // MOD_CONTROL
    [InlineData(new ushort[] { 0xA4, 0x10, 0x5C, 0x79 }, 1u | 4u | 8u)] // MOD_ALT | MOD_SHIFT | MOD_WIN
    public void The_RegisterHotKey_modifiers_come_from_the_keys_before_the_main_key(ushort[] keys, uint expected)
    {
        HotkeyBindings.RegisterModifiers(KeyChord.Of([.. keys.Select(k => new Key(k))])).Should().Be(expected);
    }
}
