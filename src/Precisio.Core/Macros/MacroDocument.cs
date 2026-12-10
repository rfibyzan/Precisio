namespace Precisio.Core.Macros;

/// <summary>The macro the main window shows: where it came from and whether it changed since.</summary>
public sealed class MacroDocument
{
    private MacroDocument(string? path, Macro macro)
    {
        Path = path;
        Macro = macro;
    }

    public string? Path { get; private set; }

    /// <summary>The file name of <see cref="Path"/>, or <c>null</c> for a macro never saved.</summary>
    /// <remarks>Split by hand: Core also builds off Windows, where <see cref="System.IO.Path"/> ignores <c>\</c>.</remarks>
    public string? FileName => Path?[(Path.LastIndexOfAny(['\\', '/']) + 1)..];

    public Macro Macro { get; private set; }

    public bool IsDirty { get; private set; }

    /// <summary>Changed since opened or saved, or never saved and not empty.</summary>
    public bool CanSave => IsDirty || (Path is null && Macro.Steps.Count > 0);

    public static MacroDocument New() => new(null, new Macro(StepList.Empty));

    public static MacroDocument Opened(string path, Macro macro) => new(path, macro);

    public void Change(Macro macro)
    {
        Macro = macro;
        IsDirty = true;
    }

    /// <summary>Puts back an earlier macro and dirty flag, as when the editor closes without saving.</summary>
    public void Restore(Macro macro, bool isDirty)
    {
        Macro = macro ?? throw new ArgumentNullException(nameof(macro));
        IsDirty = isDirty;
    }

    public void SavedAs(string path)
    {
        Path = path;
        IsDirty = false;
    }
}
