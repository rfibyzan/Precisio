using FluentAssertions;
using Precisio.Core.Clicking;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Settings;

namespace Precisio.Core.Tests.Settings;

public class SettingsFileTests
{
    private static readonly AppSettings Changed = new()
    {
        Theme = ThemeChoice.Dark,
        AlwaysOnTop = true,
        Tab = AppTab.Macro,
        MainWindow = new WindowPosition(-1500, 40),
        AutoClicker = new AutoClickerForm
        {
            Hours = "1",
            Minutes = "2",
            Seconds = "3",
            Milliseconds = "4",
            IntervalJitter = "5",
            Button = MouseButton.Middle,
            ClickType = ClickType.Double,
            RepeatMode = RepeatMode.Count,
            RepeatCount = "250",
            PositionMode = PositionMode.Fixed,
            X = "-1920",
            Y = "1079",
            PositionJitter = "3",
        },
        Playback = new MacroPlaybackForm
        {
            Speed = 0.25,
            RepeatMode = PlaybackRepeatMode.ForDuration,
            RepeatCount = "7",
            DurationMinutes = "90",
        },
    };

    [Fact]
    public void Every_setting_round_trips()
    {
        SettingsFile.Read(SettingsFile.Write(Changed)).Should().BeEquivalentTo(Changed);
    }

    [Fact]
    public void The_defaults_match_the_forms_defaults()
    {
        AppSettings defaults = AppSettings.Default;

        defaults.Theme.Should().Be(ThemeChoice.System);
        defaults.AlwaysOnTop.Should().BeFalse();
        defaults.Tab.Should().Be(AppTab.AutoClicker);
        defaults.MainWindow.Should().BeNull();
        defaults.AutoClicker.Should().BeEquivalentTo(new AutoClickerForm());
        defaults.Playback.Should().BeEquivalentTo(new MacroPlaybackForm());
    }

    [Fact]
    public void The_file_is_readable_json_with_a_version()
    {
        string json = SettingsFile.Write(Changed);

        json.Should().Contain("\"version\": 1")
            .And.Contain("\"theme\": \"dark\"")
            .And.Contain("\"tab\": \"macro\"")
            .And.Contain("\"milliseconds\": 4")
            .And.Contain("\"button\": \"middle\"")
            .And.Contain("\"repeat\": \"forDuration\"")
            .And.Contain("\"speed\": 0.25");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("{\"theme\": 5}")]
    [InlineData("{\"autoClicker\": {\"hours\": \"one\"}}")]
    [InlineData("null")]
    public void A_broken_file_gives_the_defaults(string json)
    {
        SettingsFile.Read(json).Should().BeEquivalentTo(AppSettings.Default);
    }

    [Fact]
    public void An_unknown_value_falls_back_for_that_setting_only()
    {
        const string json = """
            {
              "version": 1,
              "theme": "sepia",
              "alwaysOnTop": true,
              "tab": "editor",
              "autoClicker": { "button": "x1", "clickType": "triple", "repeat": "sometimes", "position": "fixed", "milliseconds": 30 },
              "macro": { "speed": 3, "repeat": "count", "repeatCount": 4 }
            }
            """;

        AppSettings settings = SettingsFile.Read(json);

        settings.Theme.Should().Be(ThemeChoice.System);
        settings.AlwaysOnTop.Should().BeTrue();
        settings.Tab.Should().Be(AppTab.AutoClicker);
        settings.AutoClicker.Button.Should().Be(MouseButton.Left, "the auto clicker offers left, right and middle only");
        settings.AutoClicker.ClickType.Should().Be(ClickType.Single);
        settings.AutoClicker.RepeatMode.Should().Be(RepeatMode.UntilStopped);
        settings.AutoClicker.PositionMode.Should().Be(PositionMode.Fixed);
        settings.AutoClicker.Milliseconds.Should().Be("30");
        settings.Playback.Speed.Should().Be(1, "3x is not one of the speed buttons");
        settings.Playback.RepeatCount.Should().Be("4");
    }

    [Theory]
    [InlineData("\"hours\": -1", "0")]
    [InlineData("\"hours\": 1000000000", "0")]
    [InlineData("\"hours\": 999999999", "999999999")]
    [InlineData("\"repeatCount\": -5", "10")]
    public void A_number_the_field_could_not_hold_falls_back(string field, string expectedHoursOrCount)
    {
        AppSettings settings = SettingsFile.Read("{\"autoClicker\": {" + field + "}}");

        string actual = field.Contains("hours") ? settings.AutoClicker.Hours : settings.AutoClicker.RepeatCount;
        actual.Should().Be(expectedHoursOrCount);
    }

    [Theory]
    [InlineData(-99999999, "-99999999")]
    [InlineData(-100000000, "0")]
    [InlineData(999999999, "999999999")]
    public void Coordinates_may_be_negative_within_the_field_s_nine_characters(int x, string expected)
    {
        SettingsFile.Read("{\"autoClicker\": {\"x\": " + x + "}}").AutoClicker.X.Should().Be(expected);
    }

    [Fact]
    public void A_field_that_is_not_a_whole_number_is_saved_as_its_default()
    {
        AppSettings typing = AppSettings.Default with
        {
            AutoClicker = new AutoClickerForm { Milliseconds = "", Hours = "12a", RepeatCount = " 7" },
            Playback = new MacroPlaybackForm { DurationMinutes = "" },
        };

        AppSettings read = SettingsFile.Read(SettingsFile.Write(typing));

        read.AutoClicker.Milliseconds.Should().Be("100");
        read.AutoClicker.Hours.Should().Be("0");
        read.AutoClicker.RepeatCount.Should().Be("10");
        read.Playback.DurationMinutes.Should().Be("5");
    }

    [Fact]
    public void Leading_zeros_are_not_kept()
    {
        AppSettings typed = AppSettings.Default with { AutoClicker = new AutoClickerForm { Milliseconds = "0050" } };

        SettingsFile.Read(SettingsFile.Write(typed)).AutoClicker.Milliseconds.Should().Be("50");
    }

    [Fact]
    public void A_file_from_a_newer_Precisio_is_read_as_far_as_it_is_understood()
    {
        const string json = """{ "version": 9, "theme": "light", "hotkeys": { "record": "F10" } }""";

        SettingsFile.Read(json).Theme.Should().Be(ThemeChoice.Light);
    }

    [Fact]
    public void A_missing_window_position_stays_unset()
    {
        SettingsFile.Read("""{ "mainWindow": { "x": 5 } }""").MainWindow.Should().BeNull();
        SettingsFile.Read("""{ "mainWindow": { "x": 5, "y": -7 } }""").MainWindow.Should().Be(new WindowPosition(5, -7));
    }

    [Fact]
    public void The_size_limit_leaves_room_for_any_real_file()
    {
        SettingsFile.MaxBytes.Should().Be(1024 * 1024);
        System.Text.Encoding.UTF8.GetByteCount(SettingsFile.Write(Changed)).Should().BeLessThan(2048);
    }
}
