using Precisio.App.Resources;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls.Dialogs;

namespace Precisio.App;

/// <summary>The standard Windows Open and Save dialogs, for <c>.precisio</c> files.</summary>
internal static unsafe class FileDialogs
{
    private const int PathCapacity = 32_768;
    private const string Extension = "precisio";

    /// <returns>The chosen path, or <c>null</c> if the user cancelled.</returns>
    public static string? ChooseOpen(HWND owner) =>
        Show(owner, initialName: "", OPEN_FILENAME_FLAGS.OFN_FILEMUSTEXIST, save: false);

    /// <returns>The chosen path, or <c>null</c> if the user cancelled.</returns>
    public static string? ChooseSave(HWND owner, string suggestedName) =>
        Show(owner, suggestedName, OPEN_FILENAME_FLAGS.OFN_OVERWRITEPROMPT, save: true);

    private static string? Show(HWND owner, string initialName, OPEN_FILENAME_FLAGS flags, bool save)
    {
        // Pairs of display text and pattern, each ending in a null, and one more null after the last pair.
        string filter = $"{Strings.MacroFileFilter}\0*.{Extension}\0\0";
        char[] buffer = new char[PathCapacity];
        initialName.AsSpan(0, Math.Min(initialName.Length, PathCapacity - 1)).CopyTo(buffer);

        fixed (char* filterPtr = filter)
        fixed (char* extensionPtr = Extension)
        fixed (char* bufferPtr = buffer)
        {
            var dialog = new OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = filterPtr,
                lpstrFile = bufferPtr,
                nMaxFile = PathCapacity,
                lpstrDefExt = extensionPtr,
                Flags = flags | OPEN_FILENAME_FLAGS.OFN_EXPLORER | OPEN_FILENAME_FLAGS.OFN_PATHMUSTEXIST
                    | OPEN_FILENAME_FLAGS.OFN_NOCHANGEDIR,
            };

            BOOL chosen = save ? PInvoke.GetSaveFileName(&dialog) : PInvoke.GetOpenFileName(&dialog);
            return chosen ? new string(bufferPtr) : null;
        }
    }
}
