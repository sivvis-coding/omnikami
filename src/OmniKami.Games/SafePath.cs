namespace OmniKami.Games;

/// <summary>The rules for names and paths that come from strangers: game folders and downloaded mods.</summary>
public static class SafePath
{
    // Mods are libraries and data. A program inside one is an installer or worse, and would run with the player's permissions.
    private static readonly string[] Programs =
        [".exe", ".bat", ".cmd", ".ps1", ".msi", ".scr", ".com", ".vbs", ".lnk", ".reg", ".sh", ".pif", ".hta", ".wsf", ".cpl", ".msc", ".url"];

    public static bool IsProgram(string path) => Programs.Contains(Path.GetExtension(path.TrimEnd('.', ' ')).ToLowerInvariant());

    /// <summary>Windows drops dots and spaces at the end of a name, so "a.exe." would become a program after being checked.</summary>
    public static bool IsOrdinary(string name) => name.Length > 0 && name[^1] is not ('.' or ' ') && !name.Any(Misleads);

    // They break the line or turn around what comes after, so that a name can be read as another, or as something that we say.
    private static bool Misleads(char c) => char.IsControl(c) || c is >= '\u2028' and <= '\u202E' or >= '\u2066' and <= '\u2069';

    /// <summary>What a stranger wrote, to put it in one of our texts. A long one loses the middle: the end of a name says what it is.</summary>
    public static string Shown(string text, int most)
    {
        var plain = string.Concat(text.Select(c => Misleads(c) ? ' ' : c));
        if (plain.Length <= most) return plain;
        int end = plain.Length - (most - most / 2 - 1);
        return $"{Start(plain, most / 2)}…{plain[(end < plain.Length && char.IsLowSurrogate(plain[end]) ? end + 1 : end)..]}";
    }

    /// <summary>The first letters, without leaving half of an emoji at the end.</summary>
    public static string Start(string text, int most) => text.Length <= most ? text : text[..(most > 0 && char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)];

    /// <summary>The full path, or null if it is not one, or it would land outside <paramref name="root"/> or on it.</summary>
    public static string? Inside(string root, string relative)
    {
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        try
        {
            var full = Path.GetFullPath(Path.Combine(root, relative));
            return full.Length > prefix.Length && full.StartsWith(prefix, StringComparison.Ordinal) ? full : null;
        }
        catch (Exception e) when (e is ArgumentException or PathTooLongException) { return null; }
    }
}
