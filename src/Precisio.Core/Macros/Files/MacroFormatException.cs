namespace Precisio.Core.Macros.Files;

public enum MacroFormatError
{
    /// <summary>Not JSON, or a value of the wrong JSON type.</summary>
    InvalidJson,

    /// <summary>No <c>version</c>, or one this build does not know (such as a file from a newer Precisio).</summary>
    UnsupportedVersion,

    UnknownStepType,
    MissingField,

    /// <summary>A value outside its allowed range, an unknown name, or a combination that is not allowed.</summary>
    InvalidValue,
}

/// <summary>A macro file could not be read. Nothing of it is loaded.</summary>
/// <param name="path">Where in the file, such as <c>steps[1].steps[0].keys</c>; empty for the file as a whole.</param>
public sealed class MacroFormatException(MacroFormatError error, string path, string detail)
    : Exception(path.Length == 0 ? detail : $"{path}: {detail}")
{
    public MacroFormatError Error { get; } = error;

    public string Path { get; } = path;
}
