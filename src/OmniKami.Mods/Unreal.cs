namespace OmniKami.Mods;

/// <summary>
/// What is known of the games made with Unreal. They have the program in &lt;Project&gt;/Binaries/Win64 and their files in
/// &lt;Project&gt;/Content/Paks, and load every packed file that they find there, also in the folders inside.
/// </summary>
internal static class Unreal
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private static readonly string[] Packed = [".pak", ".ucas", ".utoc"], Libraries = [".dll", ".asi"];
    public static bool IsPacked(string file) => Packed.Contains(Path.GetExtension(file), Paths);

    public static bool Is(string? program) => program is not null && Directory.Exists(Paks(program));
    public static string Home(string program) => Path.GetFullPath(Path.Combine(program, "..", ".."));
    public static string Paks(string program) => Path.Combine(Home(program), "Content", "Paks");

    /// <summary>The folders in there that are only for mods.</summary>
    public static IEnumerable<string> ForMods(string program) => !Is(program) ? [] :
        Directory.EnumerateDirectories(Paks(program)).Where(d => Path.GetFileName(d).ToLowerInvariant() is "~mods" or "logicmods" or "mods");

    /// <summary>The project that a file of a mod is for, if its path says so.</summary>
    /// <param name="name">With forward slashes, as all of them here.</param>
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

    /// <summary>Where the files of a mod go when it is not next to the program: a folder of the game, and the path from there.</summary>
    /// <param name="names">All of its files.</param>
    /// <param name="cut">How much of their names is only what they come wrapped in.</param>
    public static Func<string, (string Folder, string Path)?> Places(string program, IReadOnlyList<string> names, int cut)
    {
        var (paks, project) = (Paks(program), Home(program));
        var packed = names.Where(IsPacked).Select(Folder).ToHashSet(Paths);
        return name =>
        {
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
                    case "content" or "binaries" or "plugins": return Below(project);
                    case "engine": return Below(Path.GetDirectoryName(project)!);
                    case "paks": return Below(Path.GetDirectoryName(paks)!);
                    case "~mods" or "logicmods": return Below(paks);
                    case "ue4ss": return Below(program);
                }
            }
            // What comes with a packed file is for it, except the libraries: only the program loads them.
            return IsPacked(name) || packed.Contains(Folder(name)) && !Libraries.Contains(Path.GetExtension(name), Paths) ? (Path.Combine(paks, "~mods"), name[cut..]) : null;
        };
    }

    /// <summary>
    /// Some downloads have the same packed file in several folders, one for each colour, and the player is meant to put one. The files
    /// of each, with what comes for all of them. Empty if there is nothing to choose.
    /// </summary>
    public static IReadOnlyList<(string Name, IEnumerable<string> Files)> Choices(IReadOnlyList<string> names)
    {
        // A mod can have one with the same name for each of the two folders.
        string What(string name) => $"{name.Split('/').Contains("LogicMods", Paths)} {name[(name.LastIndexOf('/') + 1)..]}";
        // As much of the path of each as it takes to tell it from the others.
        var tops = names.Where(IsPacked).GroupBy(What, Folder, Paths).Select(g => g.Distinct(Paths).ToArray()).Where(same => same.Length > 1).SelectMany(same =>
        {
            var times = same.SelectMany(Tops).CountBy(t => t, Paths).ToDictionary(Paths);
            return same.Select(f => Tops(f).FirstOrDefault(t => times[t] == 1) ?? f);
        }).ToHashSet(Paths);
        if (tops.Count == 0) return [];
        var of = names.Select(n => (Name: n, Top: Tops(Folder(n)).LastOrDefault(tops.Contains))).ToArray();
        var common = Tops(tops.First()).Last(t => tops.All(o => IsIn(t, o)));
        return [.. tops.Order(Paths).Select(top => (top[common.Length..].Trim('/'), Files(top)))];

        // Only when somebody wants them: an archive could have thousands of versions.
        IEnumerable<string> Files(string top)
        {
            var replaced = of.Where(n => Paths.Equals(n.Top, top)).Select(n => What(n.Name)).ToHashSet(Paths);
            foreach (var n in of)
                if (n.Top is null || Paths.Equals(n.Top, top) || IsIn(n.Top, top) && !replaced.Contains(What(n.Name))) yield return n.Name;
        }
        static bool IsIn(string top, string folder) => top.Length == 0 || folder.StartsWith(top, StringComparison.OrdinalIgnoreCase) && (folder.Length == top.Length || folder[top.Length] == '/');
    }

    private static string Folder(string name) => name[..Math.Max(name.LastIndexOf('/'), 0)];

    /// <summary>The folder and all that it is in, the first one with nothing.</summary>
    private static IEnumerable<string> Tops(string folder)
    {
        yield return "";
        for (int end = folder.IndexOf('/'); end > 0; end = folder.IndexOf('/', end + 1)) yield return folder[..end];
        if (folder.Length > 0) yield return folder;
    }
}
