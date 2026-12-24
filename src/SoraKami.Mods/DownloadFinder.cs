using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using SoraKami.Games;

namespace SoraKami.Mods;

/// <summary>An archive in Downloads that is not the newest one of a recommended mod.</summary>
/// <param name="Mod">The recommended mod that it is an older download of.</param>
/// <param name="NotFor">Why it seems to be for another game. It may be wrong, so it is for the player to know and not for hiding it.</param>
/// <param name="Choice">One of the versions of the same that it brings, to put only one: the folder that it is in, or nothing for the one that is in none. Null if there is nothing to choose.</param>
public sealed record OtherDownload(string Path, ModInfo? Mod = null, string? NotFor = null, string? Choice = null);

/// <summary>Finds mods in Downloads, so that nobody has to look for them with a gamepad.</summary>
public static partial class DownloadFinder
{
    /// <summary>What the player would call it. Those of Nexus carry after the name their number, their version and when they were uploaded.</summary>
    /// <param name="download">Without its extension. It may come from a list of Vortex, which can say anything.</param>
    public static string NameOf(string download)
    {
        var all = download[..Math.Min(download.Length, 255)]; // no file has a longer name, and going through one could take hours
        return SafePath.Shown(Tail().Replace(all, "") is { Length: > 0 } name ? name : all, 100);
    }
    [GeneratedRegex(@"-\d+(?:-v?\d\w*)*-\d{9,}")] private static partial Regex Tail();

    /// <summary>How many are looked into, the newest ones.</summary>
    public const int AtMost = 30;
    private const int MostChoices = 60; // nobody goes through more of them with a gamepad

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

    /// <summary>The ones that <see cref="Find(string, IReadOnlyList{ModInfo})"/> does not give, newest first. The one with several versions, once for each.</summary>
    /// <param name="all">Every game that is known.</param>
    /// <param name="program">Folder of the game's program, or null.</param>
    /// <param name="root">Top folder of the game, or null.</param>
    public static IReadOnlyList<OtherDownload> Others(string downloads, GameProfile game, IEnumerable<GameProfile> all, string? program, string? root)
    {
        var given = Find(downloads, game.Mods).ToHashSet();
        var others = all.Where(g => g.Id != game.Id).ToArray();
        var place = new Place(program, root);
        return [.. Archives(downloads).Take(AtMost).Where(path => !given.Contains(path)).SelectMany(path =>
        {
            if (Contents(path) is not { } files) return [new OtherDownload(path)];
            if (files.Count == 0) return []; // only papers
            if (game.Mods.FirstOrDefault(m => Matches(files, m)) is { } mod) return [new(path, mod)];
            var one = new OtherDownload(path, NotFor: NotFor(files, others, place));
            return Versions.Of(files, program) is { Count: > 0 and <= MostChoices } versions ? versions.Select(v => one with { Choice = v.Name }) : [one];
        })];
    }

    /// <summary>The file of Nexus that the player has gone for, once it is all here. Null while it is not.</summary>
    public static string? Arrived(string downloads, NexusFile file) =>
        // The second copy of the same gets another name, but not another size. Some browsers keep the place with an empty one.
        file.Saved is null ? null : Archives(downloads).FirstOrDefault(p => Path.GetFileName(p) is var name && name.Contains($"-{file.Mod}-")
            && new FileInfo(p) is { Exists: true, Length: > 0 and var size } && (size == file.Bytes || name.Equals(file.Saved, StringComparison.OrdinalIgnoreCase)));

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
        var projects = files.Select(Unreal.Project).Where(p => p is not null && !Same(p, "Engine")).ToArray(); // every game has that one
        if (place.Project is { } ours)
            return projects.Length > 0 && !projects.Any(p => Same(p!, ours)) ? $"Va en la carpeta «{projects[0]}», y la de este juego es «{ours}»." : null;
        return projects.Length > 0 || Has(".ucas") || Has(".utoc") ? "Trae ficheros del motor Unreal, y este juego no lo usa."
            : Has(".pak") && place.HasNoPak ? "Trae ficheros .pak, y este juego no tiene ninguno." : null;
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>What the folder of a game says of the mods that it can take. Only looks if somebody asks.</summary>
    private sealed class Place(string? program, string? root)
    {
        private static EnumerationOptions Down(int levels) => new()
        {
            RecurseSubdirectories = true, MaxRecursionDepth = levels, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        };
        private readonly Lazy<string?> _project = new(() => FindProject(program, root));
        private readonly Lazy<bool> _noPak = new(() => Directory.Exists(root) && !Directory.EnumerateFiles(root, "*.pak", Down(int.MaxValue)).Any());

        public bool IsKnown { get; } = Directory.Exists(root) || Directory.Exists(program);
        /// <summary>Null if it is not an Unreal game.</summary>
        public string? Project => _project.Value;
        /// <summary>False if there may be one where nobody can look.</summary>
        public bool HasNoPak => _noPak.Value;

        private static string? FindProject(string? program, string? root)
        {
            IEnumerable<string> paks = program is null ? [] : [Unreal.Paks(program)];
            foreach (var top in new[] { root, program }.Where(Directory.Exists)) paks = paks.Concat(Directory.EnumerateDirectories(top!, "Paks", Down(4)));
            return paks.Where(Directory.Exists).Select(p => Path.GetDirectoryName(p)!).Where(c => Same(Path.GetFileName(c), "Content"))
                .Select(c => Path.GetFileName(Path.GetDirectoryName(c)!)).FirstOrDefault();
        }
    }
}
