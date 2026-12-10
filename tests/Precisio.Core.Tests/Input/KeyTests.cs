using FluentAssertions;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Input;

public class KeyTests
{
    [Theory]
    [InlineData("A", 0x41)]
    [InlineData("f", 0x46)]
    [InlineData("F6", 0x75)]
    [InlineData("Esc", 0x1B)]
    [InlineData("NumPad5", 0x65)]
    [InlineData("Quote", 0xDE)]
    [InlineData("Vk7E", 0x7E)]
    public void Names_parse_to_virtual_keys(string name, int virtualKey) =>
        (Key.TryParse(name, out Key key) ? key.VirtualKey : -1).Should().Be(virtualKey);

    [Fact]
    public void Every_virtual_key_round_trips_through_its_name() =>
        Enumerable.Range(0, 0x10000).Where(vk => !RoundTrips(vk)).Should().BeEmpty();

    private static bool RoundTrips(int vk) =>
        Key.TryParse(new Key((ushort)vk).Name, out Key parsed) && parsed.VirtualKey == vk;

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Hyper")]
    [InlineData("Vk1")]
    [InlineData("VkZZ")]
    public void Invalid_names_do_not_parse(string name) => Key.TryParse(name, out _).Should().BeFalse();

    [Fact]
    public void Arrows_are_extended_letters_are_not()
    {
        new Key(0x25).IsExtended.Should().BeTrue();
        Keys.A.IsExtended.Should().BeFalse();
    }

    [Fact]
    public void Modifiers_are_recognized()
    {
        Keys.Ctrl.IsModifier.Should().BeTrue();
        new Key(0xA1).IsModifier.Should().BeTrue();
        Keys.F.IsModifier.Should().BeFalse();
    }
}
