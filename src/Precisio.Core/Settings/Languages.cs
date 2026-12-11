namespace Precisio.Core.Settings;

/// <summary>The language chosen in Pengaturan.</summary>
public enum LanguageChoice
{
    /// <summary>The first of Windows' display languages Precisio has, read at start and at Simpan.</summary>
    System,
    Indonesian,
    English,
}

/// <summary>A language Precisio's text comes in.</summary>
public enum AppLanguage
{
    Indonesian,
    English,
}

public static class Languages
{
    /// <summary>
    /// The language to show. <see cref="LanguageChoice.System"/> walks <paramref name="windowsLanguages"/> (BCP 47
    /// tags, most preferred first) and takes the first Precisio has; with neither, English, which people on another
    /// Windows language are more likely to read.
    /// </summary>
    public static AppLanguage Resolve(LanguageChoice choice, IEnumerable<string> windowsLanguages)
    {
        ArgumentNullException.ThrowIfNull(windowsLanguages);
        switch (choice)
        {
            case LanguageChoice.Indonesian:
                return AppLanguage.Indonesian;
            case LanguageChoice.English:
                return AppLanguage.English;
        }

        foreach (string tag in windowsLanguages)
        {
            // "in" is the code Indonesian had before 1989; old systems may still use it.
            switch (PrimarySubtag(tag).ToLowerInvariant())
            {
                case "id" or "in":
                    return AppLanguage.Indonesian;
                case "en":
                    return AppLanguage.English;
            }
        }

        return AppLanguage.English;
    }

    private static string PrimarySubtag(string tag)
    {
        int end = tag.IndexOfAny(['-', '_']);
        return end < 0 ? tag : tag[..end];
    }
}

/// <summary>Singular or plural text for a count. Indonesian gives both the same text.</summary>
public static class Plural
{
    public static string Pick(long count, string one, string other) => count == 1 ? one : other;
}
