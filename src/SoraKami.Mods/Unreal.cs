namespace SoraKami.Mods;

/// <summary>
/// What is known of the games made with Unreal. They have the program in &lt;Project&gt;/Binaries/Win64 and their files in
/// &lt;Project&gt;/Content/Paks, and load every packed file that they find there, also in the folders inside.
/// </summary>
internal static class Unreal
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private static readonly string[] Packed = [".pak", ".ucas", ".utoc"], ForProgram = [".dll", ".asi", ".ini"],
        Settings = ["Engine.ini", "Game.ini", "GameUserSettings.ini", "Input.ini", "Scalability.ini", "DeviceProfiles.ini"];
    public static bool IsPacked(string file) => Packed.Contains(Path.GetExtension(file), Paths);
    /// <summary>Those of the player, which are not in the folder of the game. Next to the program they do nothing.</summary>
    public static bool IsSettings(string file) => Settings.Contains(Path.GetFileName(file), Paths);

    public static bool Is(string? program) => program is not null && Directory.Exists(Paks(program));
    public static string Home(string program) => Path.GetFullPath(Path.Combine(program, "..", ".."));
    public static string Paks(string program) => Path.Combine(Home(program), "Content", "Paks");

    /// <summary>The folders in there that are only for mods.</summary>
    public static IEnumerable<string> ForMods(string program) => !Is(program) ? [] :
        Directory.EnumerateDirectories(Paks(program)).Where(d => Path.GetFileName(d).ToLowerInvariant() is "~mods" or "logicmods" or "mods");

    /// <summary>The folder of UE4SS, that loads the mods that these games cannot load by themselves, or null if it is not there. It can be in one of its own or next to the program.</summary>
    public static string? Ue4ss(string program) => new[] { Path.Combine(program, "ue4ss"), program }.FirstOrDefault(d => OfUe4ss.Any(f => File.Exists(Path.Combine(d, f))));
    public static bool BringsUe4ss(IEnumerable<string> names) => names.Any(n => OfUe4ss.Contains(Path.GetFileName(n), Paths));
    private static readonly string[] OfUe4ss = ["UE4SS-settings.ini", "UE4SS.dll"];

    /// <summary>The folders of the mods for UE4SS, which have a script or a library in another one with that name. None if they come with UE4SS, because then all of it is in its place.</summary>
    /// <param name="names">With forward slashes, as all of them here.</param>
    public static HashSet<string> Scripted(IReadOnlyList<string> names) => BringsUe4ss(names) ? [] :
        names.Where(n => n.EndsWith("/scripts/main.lua", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && Folders.Of(n).EndsWith("/dlls", StringComparison.OrdinalIgnoreCase))
            .Select(n => Folders.Of(Folders.Of(n))).ToHashSet(Paths);

    /// <summary>The project that a file of a mod is for, if its path says so.</summary>
    public static string? Project(string name)
    {
        var steps = name.Split('/');
        int project = -1;
        for (int i = 1; i < steps.Length - 2; i++)
        {
            if (project < 0 && Paths.Equals(steps[i], "Plugins")) project = i - 1; // inside, each one looks like a project
            if (Paths.Equals(steps[i], "Content") && Paths.Equals(steps[i + 1], "Paks") || Paths.Equals(steps[i], "Binaries") && steps[i + 1].StartsWith("Win", StringComparison.OrdinalIgnoreCase))
                return steps[project < 0 ? i - 1 : project];
        }
        return null;
    }

    /// <summary>For the files of a mod that say by themselves where they go, a folder of the game and the path from there. Null for the rest.</summary>
    /// <param name="names">All of its files.</param>
    /// <param name="cut">How much of their names is only what they come wrapped in.</param>
    public static Func<string, (string Folder, string Path)?> Places(string program, IReadOnlyList<string> names, int cut)
    {
        var (paks, project, forMods) = (Paks(program), Home(program), Path.Combine(Paks(program), "~mods"));
        var (packed, scripted) = (names.Where(IsPacked).Select(Folders.Of).ToHashSet(Paths), Scripted(names));
        var ue4ss = scripted.Count > 0 ? Ue4ss(program) ?? Path.Combine(program, "ue4ss") : "";
        bool library = names.Any(n => Path.GetExtension(n).ToLowerInvariant() is ".dll" or ".asi");
        // Some mods have a folder there where they look for what others bring.
        var there = (library || !Directory.Exists(forMods) ? [] : Directory.EnumerateDirectories(forMods).Select(d => Path.GetFileName(d))).ToHashSet(Paths);
        return name =>
        {
            if (Folders.Steps(Folders.Of(name)).FirstOrDefault(scripted.Contains) is { } mod) return (Path.Combine(ue4ss, "Mods"), name[(mod.LastIndexOf('/') + 1)..]);
            // A folder that is also in the game says where it goes, whatever there is around it.
            var steps = name.Split('/');
            for (int i = 0; i < steps.Length - 1; i++)
            {
                (string, string) Below(string folder, int skip = 0) => (folder, string.Join('/', steps[(i + skip)..]));
                switch (steps[i].ToLowerInvariant())
                {
                    // The games of the Xbox store have everything in a folder with this name, and the program in another one than those of Steam.
                    case "content" when steps[(i + 1)..^1].Any(s => s.ToLowerInvariant() is "content" or "binaries" or "engine"): break;
                    case "binaries" when i + 2 < steps.Length && steps[i + 1].StartsWith("Win", StringComparison.OrdinalIgnoreCase): return Below(program, 2);
                    case "plugins" when i + 2 == steps.Length: break; // each one of the project has a folder, and those of the program do not need it
                    case "content" or "binaries" or "plugins": return Below(project);
                    case "engine": return Below(Path.GetDirectoryName(project)!);
                    case "paks": return Below(Path.GetDirectoryName(paks)!);
                    case "~mods" or "logicmods": return Below(paks);
                    case "mods" when scripted.Count > 0: return Below(ue4ss);
                    case "ue4ss": return Below(program);
                }
            }
            // What comes with a packed file is for it, except the libraries and their settings: only the program loads them. So are the folders
            // that come next to it, unless there is a library, that may be the one that looks in them.
            if (ForProgram.Contains(Path.GetExtension(name), Paths)) return null;
            if (Array.FindIndex(steps, 0, steps.Length - 1, there.Contains) is >= 0 and var at) return (forMods, string.Join('/', steps[at..]));
            bool withIt = packed.Contains(Folders.Of(name)) || !library && !steps.Any(Mods.Places.IsOfLoaders) && Folders.Steps(Folders.Of(name)).Any(packed.Contains);
            return IsPacked(name) || withIt ? (forMods, name[cut..]) : null;
        };
    }
}
