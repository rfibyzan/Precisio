using System.Text.Json.Serialization;

namespace Precisio.Core.Macros.Files;

// The file's JSON shape, one flat class per level. Mapping to and from the model happens in MacroFile, which
// reports where a value is wrong. Source-generated so the serializer works under Native AOT.

internal sealed class MacroFileDto
{
    public int? Version { get; set; }

    public List<StepDto>? Steps { get; set; }
}

internal sealed class StepDto
{
    public string? Type { get; set; }

    public long? DurationUs { get; set; }

    public string? Button { get; set; }

    public int? Count { get; set; }

    public string? Action { get; set; }

    public string? Direction { get; set; }

    public int? Ticks { get; set; }

    public PointDto? At { get; set; }

    public PointDto? To { get; set; }

    public List<string>? Keys { get; set; }

    public string? Text { get; set; }

    public List<StepDto>? Steps { get; set; }
}

internal sealed class PointDto
{
    public int X { get; set; }

    public int Y { get; set; }
}

[JsonSerializable(typeof(MacroFileDto))]
internal sealed partial class MacroFileJsonContext : JsonSerializerContext;
