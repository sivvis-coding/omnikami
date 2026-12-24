using System.Collections.Concurrent;
using OmniKami.Games;

namespace OmniKami.Mods;

/// <summary>An archive in Downloads that is not the newest one of a recommended mod.</summary>
/// <param name="Mod">The recommended mod that it is an older download of.</param>
/// <param name="NotFor">Why it seems to be for another game. It may be wrong, so it is for the player to know and not for hiding it.</param>
public sealed record OtherDownload(string Path, ModInfo? Mod = null, string? NotFor = null);

/// <summary>Finds mods in Downloads, so that nobody has to look for them with a gamepad.</summary>
public static class DownloadFinder
{
    /// <summary>How many are looked into, the newest ones.</summary>
    public const int AtMost = 30;

    /// <summary>Newest first.</summary>
    public static IEnumerable<string> Archives(string downloads) =>
        !Directory.Exists(downloads) ? [] :
        new DirectoryInfo(downloads).EnumerateFiles().Where(f => ModArchive.IsArchive(f.Name))
            .OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName);

    public static string? Find(string downloads, ModInfo mod) => Find(downloads, [mod])[0];

    /// <summary>For each mod, its download or null. Opens each archive once.</summary>
    public static IReadOnlyList<string?> Find(string downloads, IReadOnlyList<ModInfo> mods)
    {
        var found = new string?[mods.Count];
        if (mods.Count == 0) return found;
        foreach (var path in Archives(downloads).Take(AtMost))
        {
            if (Contents(path) is not { } files) continue;
            for (int i = 0; i < mods.Count; i++)
                if (found[i] is null && Matches(files, mods[i])) found[i] = path;
        }
        return found;
    }

    /// <summary>The ones that <see cref="Find(string, IReadOnlyList{ModInfo})"/> does not give, newest first.</summary>
    /// <param name="all">Every game that is known.</param>
    /// <param name="program">Folder of the game's program, or null.</param>
    /// <param name="root">Top folder of the game, or null.</param>
    public static IReadOnlyList<OtherDownload> Others(string downloads, GameProfile game, IEnumerable<GameProfile> all, string? program, string? root)
    {
        var given = Find(downloads, game.Mods).ToHashSet();
        var others = all.Where(g => g.Id != game.Id).ToArray();
        var place = new Place(program, root);
        return [.. Archives(downloads).Take(AtMost).Where(path => !given.Contains(path)).Select(path =>
            Contents(path) is not { } files ? new OtherDownload(path)
            : game.Mods.FirstOrDefault(m => Matches(files, m)) is { } mod ? new(path, mod)
            : new(path, NotFor: NotFor(files, others, place)))];
    }

    // Reading an archive can be slow, and the same ones are looked at again and again.
    private static readonly ConcurrentDictionary<(string, long, DateTime), IReadOnlyList<string>?> Seen = [];

    private static IReadOnlyList<string>? Contents(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return Seen.GetOrAdd((path, file.Length, file.LastWriteTimeUtc), _ =>
            {
                try { return ModArchive.List(path); }
                catch (ModException) { return null; } // still downloading, or not a mod
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>True if it has every main file, under the name it has in the download, and one of them at least is not what many mods have.</summary>
    public static bool Matches(IReadOnlyList<string> files, ModInfo mod)
    {
        var names = files.Select(f => Path.GetFileName(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var main = mod.Files.Select(f => Path.GetFileName(mod.Rename?.FirstOrDefault(r => r.Value.Equals(f, StringComparison.OrdinalIgnoreCase)).Key ?? f)).ToArray();
        return main.All(names.Contains) && !main.All(ModInstaller.IsDoor);
    }

    private static string? NotFor(IReadOnlyList<string> files, IReadOnlyList<GameProfile> others, Place place)
    {
        // One that is recommended for several games may be good for this one too.
        if (others.Where(g => g.Mods.Any(m => Matches(files, m))).Take(2).ToArray() is [var theirs])
            return $"Es {theirs.Mods.First(m => Matches(files, m)).Name}, para {theirs.Name}.";
        if (!place.IsKnown) return null;

        bool Has(string extension) => files.Any(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
        var projects = files.Select(Project).Where(p => p is not null && !Same(p, "Engine")).ToArray(); // every game has that one
        if (place.Project is { } ours)
            return projects.Length > 0 && !projects.Any(p => Same(p!, ours)) ? $"Va en la carpeta «{projects[0]}», y la de este juego es «{ours}»." : null;
        return projects.Length > 0 || Has(".ucas") || Has(".utoc") ? "Trae ficheros del motor Unreal, y este juego no lo usa."
            : Has(".pak") && place.HasNoPak ? "Trae ficheros .pak, y este juego no tiene ninguno." : null;
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Unreal games have everything in a folder with a name of their own. The one that a file goes in, if its path says so.</summary>
    private static string? Project(string file)
    {
        var steps = file.Split('/');
        int name = -1;
        for (int i = 1; i < steps.Length - 2; i++)
        {
            if (name < 0 && Same(steps[i], "Plugins")) name = i - 1; // inside, each one looks like a project
            if (Same(steps[i], "Content") && Same(steps[i + 1], "Paks") || Same(steps[i], "Binaries") && steps[i + 1].StartsWith("Win", StringComparison.OrdinalIgnoreCase))
                return steps[name < 0 ? i - 1 : name];
        }
        return null;
    }

    /// <summary>What the folder of a game says of the mods that it can take. Only looks if somebody asks.</summary>
    private sealed class Place(string? program, string? root)
    {
        private static EnumerationOptions Down(int levels) => new()
        {
            RecurseSubdirectories = true, MaxRecursionDepth = levels, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        };
        private readonly string? _top = new[] { root, program }.FirstOrDefault(Directory.Exists);
        private readonly Lazy<string?> _project = new(() => FindProject(program, root));
        private readonly Lazy<bool> _noPak = new(() => Directory.Exists(root) && !Directory.EnumerateFiles(root, "*.pak", Down(int.MaxValue)).Any());

        public bool IsKnown => _top is not null;
        /// <summary>Null if it is not an Unreal game.</summary>
        public string? Project => _project.Value;
        /// <summary>False if there may be one where nobody can look.</summary>
        public bool HasNoPak => _noPak.Value;

        // <Project>/Binaries/Win64 has the program and <Project>/Content/Paks the rest.
        private static string? FindProject(string? program, string? root)
        {
            IEnumerable<string> paks = program is null ? [] : [Path.GetFullPath(Path.Combine(program, "..", "..", "Content", "Paks"))];
            foreach (var top in new[] { root, program }.Where(Directory.Exists)) paks = paks.Concat(Directory.EnumerateDirectories(top!, "Paks", Down(4)));
            return paks.Where(Directory.Exists).Select(p => Path.GetDirectoryName(p)!).Where(c => Same(Path.GetFileName(c), "Content"))
                .Select(c => Path.GetFileName(Path.GetDirectoryName(c)!)).FirstOrDefault();
        }
    }
}
