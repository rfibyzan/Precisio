namespace Precisio.Core.Input;

/// <summary>One key or a combination such as Ctrl+S, pressed in <see cref="Keys"/> order and released in reverse.</summary>
public sealed class KeyChord : IEquatable<KeyChord>
{
    public const int MaxKeys = 5;

    private readonly Key[] _keys;

    private KeyChord(Key[] keys) => _keys = keys;

    /// <summary>Modifiers first (Ctrl, Shift, Alt, Win); other keys keep the order they were given in.</summary>
    public IReadOnlyList<Key> Keys => _keys;

    /// <exception cref="ArgumentException">No keys, a key twice, or more than <see cref="MaxKeys"/>.</exception>
    public static KeyChord Of(params Key[] keys)
    {
        if (keys.Length is 0 or > MaxKeys)
        {
            throw new ArgumentException($"A key chord has 1 to {MaxKeys} keys.", nameof(keys));
        }

        if (keys.Distinct().Count() != keys.Length)
        {
            throw new ArgumentException("A key chord cannot contain the same key twice.", nameof(keys));
        }

        // OrderBy is stable, so keys of the same group keep their given order.
        return new KeyChord(keys.OrderBy(k => k.ModifierGroup).ToArray());
    }

    /// <summary>Parses "Ctrl + Shift + F" style text; key names ignore case.</summary>
    public static bool TryParse(string text, out KeyChord? chord)
    {
        chord = null;
        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        var keys = new Key[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!Key.TryParse(parts[i], out keys[i]))
            {
                return false;
            }
        }

        if (keys.Length is 0 or > MaxKeys || keys.Distinct().Count() != keys.Length)
        {
            return false;
        }

        chord = Of(keys);
        return true;
    }

    public override string ToString() => string.Join("+", _keys.Select(k => k.Name));

    public bool Equals(KeyChord? other) => other is not null && _keys.AsSpan().SequenceEqual(other._keys);

    public override bool Equals(object? obj) => Equals(obj as KeyChord);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (Key key in _keys)
        {
            hash.Add(key);
        }

        return hash.ToHashCode();
    }
}
