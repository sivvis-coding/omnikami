using OmniKami.Games;

namespace OmniKami.Mods;

/// <summary>
/// Says where each file of a mod goes. Whoever made it laid it out to be copied over some folder of the game, and nothing says which
/// one: it is worked out from the folders that it brings and the ones that the game has.
/// </summary>
/// <param name="program">Folder of the game's program.</param>
/// <param name="top">Folder that has everything of the game, as far as it is known.</param>
internal sealed class Places(string program, string top)
{
    // Games do not bring these, and what loads the mods looks in them.
    private static readonly string[] OfLoaders = ["mods", "plugins", "scripts", "natives", "reframework", "BepInEx", "MelonLoader", "reshade-shaders"];
    private static bool IsOfLoaders(string folder) => OfLoaders.Contains(folder, StringComparer.OrdinalIgnoreCase);

    /// <summary>The folder of the program and the ones that it is in, up to the top one.</summary>
    public IEnumerable<string> Levels
    {
        get
        {
            var level = program;
            for (; level.Length > top.Length; level = Path.GetDirectoryName(level)!) yield return level;
            yield return level;
        }
    }

    /// <summary>The whole path of each file, in the same order.</summary>
    /// <param name="names">All of them, with forward slashes.</param>
    /// <param name="into">Subfolder of the program's where it goes. Empty when nobody has said it.</param>
    /// <param name="rename">Files that change name.</param>
    /// <param name="wrapped">They may come in a folder that is only the name of the mod.</param>
    public IReadOnlyList<string> Of(IReadOnlyList<string> names, string into, IReadOnlyDictionary<string, string>? rename = null, bool wrapped = false)
    {
        var (home, cut) = Match(names, wrapped);
        if (into.Length > 0) return [.. names.Select(n => Plain(Renamed(n[cut..]), Path.Combine(program, into)))];

        // The program only looks for these in its own folder, so that is what the one that they come in stands for.
        var doors = wrapped && names.FirstOrDefault(ModInstaller.IsDoor) is { } door ? Folders.Of(door[cut..]) : null;
        Func<string, (string Folder, string Path)?> unreal = Unreal.Is(program) ? Unreal.Places(program, names, cut) : _ => null;
        return
        [
            .. names.Select(n =>
            {
                if (unreal(n) is var (folder, path)) return Plain(path, folder);
                var name = n[cut..];
                return doors?.Length == 0 && !name.Contains('/') ? Plain(Renamed(name), program)
                    : doors?.Length > 0 && name.StartsWith(doors + "/", StringComparison.OrdinalIgnoreCase) ? Plain(Renamed(name[(doors.Length + 1)..]), program)
                    : Plain(Renamed(name), home);
            }),
        ];

        string Renamed(string name) => rename?.FirstOrDefault(r => r.Key.Replace('\\', '/').Equals(name, StringComparison.OrdinalIgnoreCase)).Value ?? name;
    }

    /// <summary>The folder of the game where the ones that it brings are, and how much of the start of its names is only what it comes wrapped in.</summary>
    private (string Folder, int Cut) Match(IReadOnlyList<string> names, bool wrapped)
    {
        for (int cut = 0; ;)
        {
            string[] folders = [.. names.Where(n => n.IndexOf('/', cut) >= 0).Select(n => n[cut..n.IndexOf('/', cut)]).Distinct(StringComparer.OrdinalIgnoreCase)];
            if (Levels.FirstOrDefault(l => folders.Any(f => Directory.Exists(Path.Combine(l, f)))) is { } level) return (level, cut);
            if (!wrapped || folders is not [var only] || IsOfLoaders(only) || names.Any(n => n.IndexOf('/', cut) < 0)) return (program, cut);
            cut += only.Length + 1;
        }
    }

    /// <summary>The name that Windows will really use, so that "x.exe." or "a/./b" cannot pass for something else.</summary>
    private string Plain(string relative, string folder)
    {
        if (relative.Contains(':')) throw new ModException($"El mod trae un nombre no permitido ({relative}).");
        return Inside(Path.GetRelativePath(top, Inside(relative, folder)), top).TrimEnd('.', ' ');
    }

    public static string Inside(string relative, string folder) => SafePath.Inside(folder, relative) ?? throw new ModException($"El mod intenta salir de la carpeta del juego ({relative}).");
}
