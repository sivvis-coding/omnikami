namespace OmniKami.Windows;

/// <summary>Turns the paths written in game folders into real ones.</summary>
public static class KnownFolders
{
    /// <param name="gameFolder">Folder of the executable; null if it is not known yet.</param>
    /// <returns>Null if the path needs the game folder and it is not known, or if it would leave its own folder.</returns>
    public static string? Resolve(string path, string? gameFolder)
    {
        path = path.Replace('\\', '/');
        var (root, rest) = path.IndexOf('/') is > 0 and var i ? (path[..i].ToUpperInvariant(), path[(i + 1)..]) : (path, "");
        var real = root switch
        {
            "%LOCALAPPDATA%" => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "%APPDATA%" => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "%DOCUMENTS%" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "%GAME%" => gameFolder,
            _ => null,
        };
        if (string.IsNullOrEmpty(real)) return null;
        // GameChecker refuses strange paths already. This is the second lock: whatever is written, it cannot get out.
        var inside = Path.TrimEndingDirectorySeparator(Path.GetFullPath(real)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(real, rest));
        return full.StartsWith(inside, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    public static string Downloads() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
}
