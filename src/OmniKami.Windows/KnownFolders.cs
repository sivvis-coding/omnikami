namespace OmniKami.Windows;

/// <summary>Turns the paths written in game folders into real ones.</summary>
public static class KnownFolders
{
    /// <param name="gameFolder">Folder of the executable; null if it is not known yet.</param>
    /// <returns>Null if the path needs the game folder and it is not known.</returns>
    public static string? Resolve(string path, string? gameFolder)
    {
        var (root, rest) = path.IndexOf('/') is > 0 and var i ? (path[..i].ToUpperInvariant(), path[(i + 1)..]) : (path, "");
        var real = root switch
        {
            "%LOCALAPPDATA%" => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "%APPDATA%" => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "%DOCUMENTS%" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "%GAME%" => gameFolder,
            _ => null,
        };
        return string.IsNullOrEmpty(real) ? null : Path.GetFullPath(Path.Combine(real, rest));
    }

    public static string Downloads() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
}
