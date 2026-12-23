namespace OmniKami.Games;

/// <summary>The rules for names and paths that come from strangers: game folders and downloaded mods.</summary>
public static class SafePath
{
    // Mods are libraries and data. A program inside one is an installer or worse, and would run with the player's permissions.
    private static readonly string[] Programs =
        [".exe", ".bat", ".cmd", ".ps1", ".msi", ".scr", ".com", ".vbs", ".lnk", ".reg", ".sh", ".pif", ".hta", ".wsf", ".cpl", ".msc", ".url"];

    public static bool IsProgram(string path) => Programs.Contains(Path.GetExtension(path.TrimEnd('.', ' ')).ToLowerInvariant());

    /// <summary>Windows drops dots and spaces at the end of a name, so "a.exe." would become a program after being checked.</summary>
    public static bool IsOrdinary(string name) => name.Length > 0 && name[^1] is not ('.' or ' ') && !name.Any(char.IsControl);

    /// <summary>The full path, or null if it would land outside <paramref name="root"/> or on it.</summary>
    public static string? Inside(string root, string relative)
    {
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, relative));
        return full.Length > prefix.Length && full.StartsWith(prefix, StringComparison.Ordinal) ? full : null;
    }
}
