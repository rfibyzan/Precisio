using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Precisio.Core.Input;

namespace Precisio.Core.Macros.Files;

/// <summary>Reads and writes <c>.precisio</c> files: versioned JSON holding a macro's steps.</summary>
public static class MacroFile
{
    public const int CurrentVersion = 1;

    /// <summary>The largest file Precisio opens; anything larger is refused before it is read.</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    private static readonly MacroFileJsonContext s_json = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,

        // Keep typed text such as "✓" readable in the file. Safe: the output is a local file, never HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    public static string Write(Macro macro) => JsonSerializer.Serialize(
        new MacroFileDto { Version = CurrentVersion, Steps = macro.Steps.Select(ToDto).ToList() },
        s_json.MacroFileDto);

    /// <exception cref="MacroFormatException">The text is not a macro this version can read.</exception>
    public static Macro Read(string json)
    {
        MacroFileDto? file;
        try
        {
            file = JsonSerializer.Deserialize(json, s_json.MacroFileDto);
        }
        catch (JsonException error)
        {
            throw new MacroFormatException(MacroFormatError.InvalidJson, "", error.Message);
        }

        if (file is null)
        {
            throw new MacroFormatException(MacroFormatError.InvalidJson, "", "The file is empty.");
        }

        if (file.Version != CurrentVersion)
        {
            throw new MacroFormatException(MacroFormatError.UnsupportedVersion, "",
                file.Version is null ? "The file has no version." : $"Version {file.Version} is not supported.");
        }

        return new Macro(ToSteps(file.Steps, "steps"));
    }

    private static StepList ToSteps(List<StepDto>? steps, string path)
    {
        if (steps is null)
        {
            throw Missing(path);
        }

        var result = new MacroStep[steps.Count];
        for (int i = 0; i < steps.Count; i++)
        {
            // System.Text.Json does not enforce nullable annotations: "[null]" arrives as a null element.
            result[i] = steps[i] is { } step
                ? ToStep(step, $"{path}[{i}]")
                : throw Invalid($"{path}[{i}]", "A step cannot be null.");
        }

        return new StepList(result);
    }

    private static MacroStep ToStep(StepDto dto, string path) => dto.Type switch
    {
        null => throw Missing(path + ".type"),
        "wait" => Make(path, () => new WaitStep(Required(dto.DurationUs, path, "durationUs"))),
        "click" => Make(path, () => new ClickStep(ToButton(dto.Button, path), Required(dto.Count, path, "count"), ToPoint(dto.At))),
        "mouseButton" => Make(path, () => new MouseButtonStep(ToButton(dto.Button, path), ToButtonAction(dto.Action, path), ToPoint(dto.At))),
        "scroll" => Make(path, () => new ScrollStep(ToDirection(dto.Direction, path), Required(dto.Ticks, path, "ticks"), ToPoint(dto.At))),
        "move" => new MoveStep(ToPoint(dto.To) ?? throw Missing(path + ".to")),
        "key" => Make(path, () => new KeyStep(ToChord(dto.Keys, path), ToKeyAction(dto.Action, path))),
        "holdFor" => Make(path, () => new HoldForStep(ToTarget(dto, path), Required(dto.DurationUs, path, "durationUs"))),
        "typeText" => Make(path, () => new TypeTextStep(dto.Text ?? throw Missing(path + ".text"))),
        "repeat" => ToRepeat(dto, path),
        "holdWhile" => ToHoldWhile(dto, path),
        _ => throw new MacroFormatException(MacroFormatError.UnknownStepType, path, $"Unknown step type \"{dto.Type}\"."),
    };

    private static RepeatStep ToRepeat(StepDto dto, string path)
    {
        StepList steps = ToSteps(dto.Steps, path + ".steps");
        return Make(path, () => new RepeatStep(dto.Count, steps));
    }

    private static HoldWhileStep ToHoldWhile(StepDto dto, string path)
    {
        HoldTarget target = ToTarget(dto, path);
        StepList steps = ToSteps(dto.Steps, path + ".steps");
        return new HoldWhileStep(target, steps);
    }

    private static HoldTarget ToTarget(StepDto dto, string path) => (dto.Keys, dto.Button) switch
    {
        ({ } keys, null) => new HeldKeys(ToChord(keys, path)),
        (null, { } button) => Make(path, () => new HeldMouseButton(ToButton(button, path), ToPoint(dto.At))),
        _ => throw Invalid(path, "A hold needs either \"keys\" or \"button\", not both."),
    };

    private static KeyChord ToChord(List<string>? names, string path)
    {
        if (names is null)
        {
            throw Missing(path + ".keys");
        }

        var keys = new Key[names.Count];
        for (int i = 0; i < names.Count; i++)
        {
            if (names[i] is null || !Key.TryParse(names[i], out keys[i]))
            {
                throw Invalid(path + ".keys", $"Unknown key \"{names[i]}\".");
            }
        }

        try
        {
            return KeyChord.Of(keys);
        }
        catch (ArgumentException error)
        {
            throw Invalid(path + ".keys", error.Message);
        }
    }

    private static MouseButton ToButton(string? name, string path) => name switch
    {
        null => throw Missing(path + ".button"),
        "left" => MouseButton.Left,
        "right" => MouseButton.Right,
        "middle" => MouseButton.Middle,
        "x1" => MouseButton.X1,
        "x2" => MouseButton.X2,
        _ => throw Invalid(path + ".button", $"Unknown mouse button \"{name}\"."),
    };

    private static ButtonAction ToButtonAction(string? name, string path) => name switch
    {
        null => throw Missing(path + ".action"),
        "down" => ButtonAction.Down,
        "up" => ButtonAction.Up,
        _ => throw Invalid(path + ".action", $"Unknown action \"{name}\"."),
    };

    private static KeyAction ToKeyAction(string? name, string path) => name switch
    {
        null => throw Missing(path + ".action"),
        "press" => KeyAction.Press,
        "down" => KeyAction.Down,
        "up" => KeyAction.Up,
        _ => throw Invalid(path + ".action", $"Unknown action \"{name}\"."),
    };

    private static ScrollDirection ToDirection(string? name, string path) => name switch
    {
        null => throw Missing(path + ".direction"),
        "up" => ScrollDirection.Up,
        "down" => ScrollDirection.Down,
        "left" => ScrollDirection.Left,
        "right" => ScrollDirection.Right,
        _ => throw Invalid(path + ".direction", $"Unknown direction \"{name}\"."),
    };

    private static ScreenPoint? ToPoint(PointDto? point) => point is null ? null : new ScreenPoint(point.X, point.Y);

    private static T Required<T>(T? value, string path, string field)
        where T : struct => value ?? throw Missing($"{path}.{field}");

    /// <summary>Builds a step, turning the model's own range checks into a format error at <paramref name="path"/>.</summary>
    private static T Make<T>(string path, Func<T> create)
    {
        try
        {
            return create();
        }
        catch (ArgumentException error)
        {
            throw Invalid(path, error.Message);
        }
    }

    private static MacroFormatException Missing(string path) =>
        new(MacroFormatError.MissingField, path, "This field is required.");

    private static MacroFormatException Invalid(string path, string detail) =>
        new(MacroFormatError.InvalidValue, path, detail);

    private static StepDto ToDto(MacroStep step) => step switch
    {
        WaitStep wait => new StepDto { Type = "wait", DurationUs = wait.DurationUs },
        ClickStep click => new StepDto { Type = "click", Button = Name(click.Button), Count = click.Count, At = ToDto(click.At) },
        MouseButtonStep button => new StepDto
        {
            Type = "mouseButton",
            Button = Name(button.Button),
            Action = button.Action == ButtonAction.Down ? "down" : "up",
            At = ToDto(button.At),
        },
        ScrollStep scroll => new StepDto
        {
            Type = "scroll",
            Direction = scroll.Direction.ToString().ToLowerInvariant(),
            Ticks = scroll.Ticks,
            At = ToDto(scroll.At),
        },
        MoveStep move => new StepDto { Type = "move", To = ToDto(move.To) },
        KeyStep key => new StepDto { Type = "key", Keys = Names(key.Keys), Action = key.Action.ToString().ToLowerInvariant() },
        HoldForStep hold => WithTarget(new StepDto { Type = "holdFor", DurationUs = hold.DurationUs }, hold.Target),
        TypeTextStep text => new StepDto { Type = "typeText", Text = text.Text },
        RepeatStep repeat => new StepDto { Type = "repeat", Count = repeat.Count, Steps = repeat.Steps.Select(ToDto).ToList() },
        HoldWhileStep hold => WithTarget(new StepDto { Type = "holdWhile", Steps = hold.Steps.Select(ToDto).ToList() }, hold.Target),
        _ => throw new NotSupportedException(step.GetType().Name),
    };

    private static StepDto WithTarget(StepDto dto, HoldTarget target)
    {
        switch (target)
        {
            case HeldKeys keys:
                dto.Keys = Names(keys.Keys);
                break;
            case HeldMouseButton mouse:
                dto.Button = Name(mouse.Button);
                dto.At = ToDto(mouse.At);
                break;
        }

        return dto;
    }

    private static List<string> Names(KeyChord chord) => chord.Keys.Select(k => k.Name).ToList();

    private static string Name(MouseButton button) => button.ToString().ToLowerInvariant();

    private static PointDto? ToDto(ScreenPoint? point) => point is { } p ? new PointDto { X = p.X, Y = p.Y } : null;
}
