using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Files;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros;

public class MacroFileTests
{
    [Fact]
    public void Every_step_type_round_trips()
    {
        Macro macro = Macro(
            Wait(1000),
            Click(MouseButton.X2, 2, At(-5, 7)),
            MouseDown(MouseButton.Left, null),
            MouseUp(MouseButton.Middle, At(0, 0)),
            Scroll(ScrollDirection.Left, 3, null),
            Move(At(1, 2)),
            Key(KeyAction.Down, Keys.Ctrl, Keys.S),
            Key(KeyAction.Press, new Key(0x7E)),
            HoldFor(KeyChord.Of(Keys.W), 2000),
            HoldForMouse(MouseButton.Right, At(3, 4), 1500),
            Type("Budi ✓ 😀\n\"q\""),
            Forever(Wait(1), Repeat(5, HoldWhile(Keys.Shift, Press(Keys.A)))),
            HoldWhile(MouseButton.Left, null));

        MacroFile.Read(MacroFile.Write(macro)).Should().Be(macro);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0xFF)]
    [InlineData(0x100)]
    [InlineData(0xFFFF)]
    public void Keys_without_names_survive_a_save(int virtualKey)
    {
        Macro macro = Macro(Press(new Key((ushort)virtualKey)));

        MacroFile.Read(MacroFile.Write(macro)).Should().Be(macro);
    }

    [Fact]
    public void An_empty_macro_round_trips() =>
        MacroFile.Read(MacroFile.Write(Macro())).Should().Be(Macro());

    [Fact]
    public void Written_file_matches_the_documented_shape() =>
        MacroFile.Write(Macro(Repeat(5, Press(Keys.F))))
            .Should().Contain("\"version\": 1")
            .And.Contain("\"type\": \"repeat\"")
            .And.Contain("\"count\": 5")
            .And.Contain("\"keys\": [")
            .And.Contain("\"F\"")
            .And.Contain("\"action\": \"press\"");

    [Fact]
    public void Unicode_text_stays_readable() => MacroFile.Write(Macro(Type("Budi ✓"))).Should().Contain("Budi ✓");

    [Fact]
    public void Repeat_without_count_is_forever() =>
        MacroFile.Read("""{"version":1,"steps":[{"type":"repeat","steps":[{"type":"wait","durationUs":1}]}]}""")
            .Steps[0].Should().Be(Forever(Wait(0.001)));

    [Fact]
    public void Unknown_fields_are_ignored() =>
        MacroFile.Read("""{"version":1,"author":"x","steps":[{"type":"wait","durationUs":5,"note":"hi"}]}""")
            .Should().Be(Macro(Wait(0.005)));

    [Theory]
    [InlineData("not json", MacroFormatError.InvalidJson, "")]
    [InlineData("""{"steps":[]}""", MacroFormatError.UnsupportedVersion, "")]
    [InlineData("""{"version":2,"steps":[]}""", MacroFormatError.UnsupportedVersion, "")]
    [InlineData("""{"version":1}""", MacroFormatError.MissingField, "steps")]
    [InlineData("""{"version":1,"steps":[{"type":"teleport"}]}""", MacroFormatError.UnknownStepType, "steps[0]")]
    [InlineData("""{"version":1,"steps":[{"durationUs":5}]}""", MacroFormatError.MissingField, "steps[0].type")]
    [InlineData("""{"version":1,"steps":[{"type":"wait"}]}""", MacroFormatError.MissingField, "steps[0].durationUs")]
    [InlineData("""{"version":1,"steps":[{"type":"wait","durationUs":-1}]}""", MacroFormatError.InvalidValue, "steps[0]")]
    [InlineData("""{"version":1,"steps":[{"type":"repeat","count":0,"steps":[]}]}""", MacroFormatError.InvalidValue, "steps[0]")]
    [InlineData("""{"version":1,"steps":[{"type":"repeat","steps":[{"type":"key","keys":["Hyper"],"action":"press"}]}]}""", MacroFormatError.InvalidValue, "steps[0].steps[0].keys")]
    [InlineData("""{"version":1,"steps":[{"type":"click","button":"thumb","count":1}]}""", MacroFormatError.InvalidValue, "steps[0].button")]
    [InlineData("""{"version":1,"steps":[{"type":"holdFor","keys":["W"],"button":"left","durationUs":5000}]}""", MacroFormatError.InvalidValue, "steps[0]")]
    [InlineData("""{"version":1,"steps":[{"type":"holdFor","durationUs":5000}]}""", MacroFormatError.InvalidValue, "steps[0]")]
    [InlineData("""{"version":1,"steps":[{"type":"wait","durationUs":"soon"}]}""", MacroFormatError.InvalidJson, "")]
    [InlineData("""{"version":1,"steps":[{"type":"wait","durationUs":9223372036854775807}]}""", MacroFormatError.InvalidValue, "steps[0]")]
    [InlineData("""{"version":1,"steps":[null]}""", MacroFormatError.InvalidValue, "steps[0]")]
    [InlineData("""{"version":1,"steps":[{"type":"repeat","steps":[null]}]}""", MacroFormatError.InvalidValue, "steps[0].steps[0]")]
    [InlineData("""{"version":1,"steps":[{"type":"holdWhile","keys":[null],"steps":[]}]}""", MacroFormatError.InvalidValue, "steps[0].keys")]
    [InlineData("""{"version":1,"steps":[{"type":"key","keys":[null],"action":"press"}]}""", MacroFormatError.InvalidValue, "steps[0].keys")]
    public void Bad_files_report_reason_and_path(string json, MacroFormatError error, string path) =>
        FluentActions.Invoking(() => MacroFile.Read(json)).Should().Throw<MacroFormatException>()
            .Which.Should().Match<MacroFormatException>(e => e.Error == error && e.Path == path);
}
