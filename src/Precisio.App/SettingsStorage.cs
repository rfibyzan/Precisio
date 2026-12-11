using Precisio.Core.Settings;

namespace Precisio.App;

/// <summary>Reads and writes <c>%APPDATA%\Precisio\settings.json</c>; the format is <see cref="SettingsFile"/>'s.</summary>
internal static class SettingsStorage
{
    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Precisio", "settings.json");

    /// <summary>The saved settings, or the defaults when there are none Precisio can read.</summary>
    public static AppSettings Load()
    {
        try
        {
            var file = new FileInfo(FilePath);
            if (!file.Exists || file.Length > SettingsFile.MaxBytes)
            {
                return AppSettings.Default;
            }

            return SettingsFile.Read(File.ReadAllText(FilePath));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return AppSettings.Default;
        }
    }

    /// <summary>
    /// Writes the settings to a temporary file and moves it over the old one, so a crash or a full disk never
    /// leaves half a file.
    /// </summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder or the file is read-only.</exception>
    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, SettingsFile.Write(settings));
        File.Move(temporary, FilePath, overwrite: true);
    }

    /// <summary>Saves, and reports whether it worked; for exits, where there is no one left to tell.</summary>
    public static bool TrySave(AppSettings settings)
    {
        try
        {
            Save(settings);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
