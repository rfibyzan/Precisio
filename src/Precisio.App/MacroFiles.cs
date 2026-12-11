using System.Text;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Files;

namespace Precisio.App;

/// <summary>A file too large to be a macro; refused before reading it.</summary>
internal sealed class MacroFileTooLargeException(string path)
    : IOException($"{path} is larger than {MacroFiles.MaxBytes} bytes.");

/// <summary>Reads and writes <c>.precisio</c> files.</summary>
internal static class MacroFiles
{
    public const long MaxBytes = MacroFile.MaxBytes;

    /// <exception cref="MacroFileTooLargeException">The file is over <see cref="MaxBytes"/>.</exception>
    /// <exception cref="MacroFormatException">The file is not a macro this build can read.</exception>
    public static Macro Load(string path)
    {
        if (new FileInfo(path).Length > MaxBytes)
        {
            throw new MacroFileTooLargeException(path);
        }

        return MacroFile.Read(File.ReadAllText(path, Encoding.UTF8));
    }

    /// <summary>Writes beside the file first and then replaces it, so a failed save never truncates the old one.</summary>
    public static void Save(string path, Macro macro)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, MacroFile.Write(macro), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, path, overwrite: true);
    }
}
