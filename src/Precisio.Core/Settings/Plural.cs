namespace Precisio.Core.Settings;

/// <summary>Singular or plural text for a count.</summary>
public static class Plural
{
    public static string Pick(long count, string one, string other) => count == 1 ? one : other;
}
