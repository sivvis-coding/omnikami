using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SoraKami.Windows;

/// <param name="Folder">Where it is installed.</param>
/// <param name="Build">Changes with every update, so it tells whether the game is still the same.</param>
public sealed record InstalledGame(int AppId, string Name, string Folder, string? Build);

/// <summary>Reads which Steam games are installed, on every disk. It only reads Steam's own files.</summary>
public static partial class SteamLibrary
{
    /// <summary>Not games, though Steam lists them as such.</summary>
    public static IReadOnlyList<int> NotGames { get; } =
    [
        228980, 250820, 1070560, 1391110, 1493710, 1628350, 2180100, // what Steam needs for itself
        // Open while playing, so they would be taken for the game: Lossless Scaling, Borderless Gaming, Special K,
        // Controller Companion, DSX, Wallpaper Engine, Soundpad, DisplayFusion and Fences.
        993090, 388080, 1157970, 367670, 1812620, 431960, 629520, 227260, 607380,
    ];

    public static string? SteamFolder() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;

    public static IReadOnlyList<InstalledGame> Installed() => SteamFolder() is { } steam ? Installed(steam) : [];

    public static IReadOnlyList<InstalledGame> Installed(string steam)
    {
        var games = new Dictionary<int, InstalledGame>();
        foreach (var library in Libraries(steam))
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue; // a disk that is not plugged in
            foreach (var manifest in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                var text = TryRead(manifest);
                if (!int.TryParse(Value(text, "appid"), out var id) || NotGames.Contains(id)) continue;
                if (Value(text, "name") is not { Length: > 0 } name || Value(text, "installdir") is not { Length: > 0 } dir) continue;
                var folder = Path.Combine(apps, "common", dir);
                if (Directory.Exists(folder)) games.TryAdd(id, new(id, name, folder, Value(text, "buildid")));
            }
        }
        return [.. games.Values.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static IEnumerable<string> Libraries(string steam)
    {
        var text = TryRead(Path.Combine(steam, "steamapps", "libraryfolders.vdf"));
        return Pair().Matches(text).Where(m => m.Groups[1].Value == "path").Select(m => Unescape(m.Groups[2].Value))
            .Prepend(steam).Select(p => p.Replace('\\', '/').TrimEnd('/')).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string? Value(string text, string key) =>
        Pair().Matches(text).FirstOrDefault(m => m.Groups[1].Value.Equals(key, StringComparison.OrdinalIgnoreCase))?.Groups[2].Value is { } v ? Unescape(v) : null;

    private static string Unescape(string s) => s.Replace("\\\\", "\\").Replace("\\\"", "\"");

    private static string TryRead(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; } // Steam may be writing it
    }

    [GeneratedRegex("""^\s*"([^"]+)"\s+"((?:\\.|[^"\\])*)"\s*$""", RegexOptions.Multiline)]
    private static partial Regex Pair();
}
