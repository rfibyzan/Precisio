using System.Globalization;
using Precisio.App.Resources;
using Precisio.Core.Settings;
using Windows.Win32;

namespace Precisio.App.Ui;

/// <summary>
/// The language the UI shows. <see cref="Strings"/> reads its text for <see cref="Strings.Culture"/>: Indonesian is
/// the main resource, English the satellite Native AOT compiles into the exe.
/// </summary>
internal static unsafe class Localization
{
    /// <summary>Asks for language names ("id-ID") rather than numbers.</summary>
    private const uint MUI_LANGUAGE_NAME = 0x8;

    private static readonly CultureInfo s_english = new("en");

    /// <summary>The choice from Pengaturan; <see cref="Language"/> is what it resolved to.</summary>
    public static LanguageChoice Choice { get; private set; }

    public static AppLanguage Language { get; private set; }

    /// <summary>The language Ikuti Windows gives now.</summary>
    public static AppLanguage WindowsLanguage => Languages.Resolve(LanguageChoice.System, WindowsLanguages());

    /// <summary>Shows <paramref name="choice"/> from now on. Open windows relabel themselves (ApplyLanguage).</summary>
    public static void Apply(LanguageChoice choice)
    {
        Choice = choice;
        Language = Languages.Resolve(choice, WindowsLanguages());

        // The invariant culture goes straight to the main (Indonesian) resource, without looking for a satellite.
        Strings.Culture = Language == AppLanguage.English ? s_english : CultureInfo.InvariantCulture;
        StepText.ResetUnits();
    }

    /// <summary>The user's display languages in Windows, most preferred first; none if Windows will not say.</summary>
    private static string[] WindowsLanguages()
    {
        uint count = 0;
        uint length = 0;
        if (!PInvoke.GetUserPreferredUILanguages(MUI_LANGUAGE_NAME, &count, default, &length) || length == 0)
        {
            return [];
        }

        // A list of names, each ended by a null, and the list by one more.
        char[] buffer = new char[length];
        fixed (char* names = buffer)
        {
            if (!PInvoke.GetUserPreferredUILanguages(MUI_LANGUAGE_NAME, &count, names, &length))
            {
                return [];
            }
        }

        return Names(buffer);
    }

    /// <summary>The names in a null-separated list. By hand: string.Split costs Native AOT more than this loop.</summary>
    private static string[] Names(char[] list)
    {
        var names = new List<string>();
        int start = 0;
        for (int i = 0; i <= list.Length; i++)
        {
            if (i == list.Length || list[i] == '\0')
            {
                if (i > start)
                {
                    names.Add(new string(list, start, i - start));
                }

                start = i + 1;
            }
        }

        return [.. names];
    }
}
