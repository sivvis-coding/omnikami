using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using OmniKami.Games;

namespace OmniKami.Mods;

/// <summary>A mod that is in the game and this app did not put there.</summary>
/// <param name="Mod">Which of the known ones it is, or null when it is none of them.</param>
/// <param name="Files">Whole paths.</param>
/// <param name="Place">Folder that it is in, as the player would look for it. Empty for the one of the program.</param>
/// <param name="Vortex">It was put there with Vortex, another mod manager.</param>
/// <param name="Unsure">Of its files, the ones that seem to be of it and may be of another one.</param>
/// <param name="Elsewhere">How many more files it has in folders where the game has its own. Those are left alone.</param>
public sealed record FoundMod(ModInfo? Mod, string Name, IReadOnlyList<string> Files, string Place, bool Vortex, IReadOnlyList<string> Unsure, int Elsewhere);

/// <summary>
/// Tells one mod from another among the files of a game. It only looks where games have nothing of their own, so
/// nothing that the lists of Vortex say can add a file of the game to a mod.
/// </summary>
/// <param name="program">Folder of the game's program.</param>
/// <param name="top">Folder that has everything of the game.</param>
internal sealed class FoundMods(string program, string top)
{
    private static readonly string[] Packed = [".pak", ".ucas", ".utoc"];
    private readonly string _paks = Paks(program), _ue4ss = Path.Combine(program, "ue4ss");
    private readonly string[] _folders = [.. ForMods(program)];

    /// <summary>Unreal games have their files in &lt;Project&gt;/Content/Paks, and the program in &lt;Project&gt;/Binaries/Win64.</summary>
    public static string Paks(string program) => Path.GetFullPath(Path.Combine(program, "..", "..", "Content", "Paks"));

    /// <summary>In there, they load whatever is in these.</summary>
    public static IEnumerable<string> ForMods(string program) => !Directory.Exists(Paks(program)) ? [] :
        Directory.EnumerateDirectories(Paks(program)).Where(d => Path.GetFileName(d).ToLowerInvariant() is "~mods" or "logicmods" or "mods");

    /// <param name="known">The recommended ones that are there, with their files.</param>
    /// <param name="beside">What else there is next to the program that looks like a mod.</param>
    /// <param name="taken">Whether a file is of a mod that was installed from here.</param>
    public IReadOnlyList<FoundMod> Tell(IReadOnlyList<(ModInfo Mod, string[] Files)> known, IReadOnlyList<string> beside, Func<string, bool> taken)
    {
        // The library that loads the .asi files loads all of them. It stays while there is another one.
        var plugins = Directory.EnumerateFiles(program, "*.asi").ToArray();
        var mine = known.Select(m => (m.Mod, Files: m.Files.Any(IsPlugin) && plugins.Except(m.Files, Paths).Any() ? [.. m.Files.Where(f => !ModInstaller.IsDoor(f))] : m.Files)).ToArray();
        var named = mine.SelectMany(m => m.Files).ToHashSet(Paths);
        var loose = beside.Concat(known.SelectMany(m => m.Files).Where(ModInstaller.IsDoor)).Where(f => !named.Contains(f)).ToHashSet(Paths);
        // Their settings are next to them, with the same name.
        var settings = loose.Where(IsPlugin).Select(f => Path.ChangeExtension(f, ".ini")).Where(File.Exists);
        string[] all = [.. loose.Concat(settings).Concat(Folders.Below(_ue4ss)).Concat(_folders.SelectMany(Folders.Below)).Distinct(Paths).Where(f => !named.Contains(f) && !taken(f) && SafePath.Inside(top, f) is not null)];

        var vortex = new VortexLists([top, program, _paks, _ue4ss, .. _folders]);
        vortex.Mark(all, shared: _folders);
        var listed = all.Where(f => vortex.SourceOf(f) is not null).ToLookup(Stem, f => vortex.SourceOf(f));
        var ofUe4ss = vortex.SourceOf(Path.Combine(_ue4ss, "UE4SS.dll"));

        return
        [
            .. mine.Select(m => new FoundMod(m.Mod, m.Mod.Name, m.Files, Place(m.Files), m.Files.Any(vortex.HasPut), Doubtful(m.Mod, m.Files), 0)),
            .. all.Where(f => !VortexLists.IsOwn(f)).GroupBy(Which)
                // A text that somebody left there is not a mod.
                .Where(g => g.Key.Source is not null || g.Any(f => loose.Contains(f) || IsUe4ss(f) || Packed.Contains(Path.GetExtension(f), Paths)))
                .Select(g => Unknown(g.Key.Source, [.. g.Order(Paths)])).OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase),
        ];

        // The files of a mod have the same name. When Vortex says of which one they are, they can have any.
        (string? Source, string Stem) Which(string file) =>
            (vortex.SourceOf(file) ?? listed[Stem(file)].FirstOrDefault() ?? (IsUe4ss(file) ? ofUe4ss : null)) is { } source ? (source, "") : (null, IsUe4ss(file) ? _ue4ss : Stem(file));

        // When its library has another name it may be any of the ones that there are.
        static string[] Doubtful(ModInfo mod, string[] files) =>
            files.Where(f => ModInstaller.IsDoor(f) && !mod.Files.Any(own => Path.GetFileName(own).Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase))).ToArray() is { Length: > 1 } several ? several : [];

        FoundMod Unknown(string? source, string[] files) => new(null,
            source is not null ? VortexLists.NameOf(source) : files.Any(IsUe4ss) ? "UE4SS" : files.FirstOrDefault(ModInstaller.IsDoor) is { } door ? Path.GetFileName(door) : Path.GetFileNameWithoutExtension(files[0]),
            files, Place(files), files.Any(vortex.HasPut), source is null ? [] : [.. files.Where(f => vortex.SourceOf(f) is null)],
            vortex.FilesOf(source).Count(f => !files.Contains(f, Paths) && !named.Contains(f) && !taken(f) && SafePath.Inside(top, f) is not null && File.Exists(f)));
    }

    private bool IsUe4ss(string file) => IsIn(_ue4ss, file) || Path.GetFileName(file).Equals("dwmapi.dll", StringComparison.OrdinalIgnoreCase) && Directory.Exists(_ue4ss);

    /// <summary>From the program, or from where the game has its packed files.</summary>
    private string Place(string[] files) => Path.GetDirectoryName(files[0])![(IsIn(_paks, files[0]) ? _paks : program).Length..].TrimStart(Path.DirectorySeparatorChar);

    // Windows does not tell capitals apart.
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private static bool IsPlugin(string file) => Path.GetExtension(file).Equals(".asi", StringComparison.OrdinalIgnoreCase);
    private static bool IsIn(string folder, string file) => file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    private static string Stem(string file) => file[..^Path.GetExtension(file).Length].ToLowerInvariant();
}

/// <summary>What Vortex says that it has put in a game. It leaves a list in the folders where it puts things, and a mark in the ones that it makes.</summary>
internal sealed partial class VortexLists
{
    private sealed record Contents([property: JsonPropertyName("files")] IReadOnlyList<Entry?>? Files);
    private sealed record Entry([property: JsonPropertyName("relPath")] string? Path, [property: JsonPropertyName("target")] string? Target, [property: JsonPropertyName("source")] string? Source);

    private static readonly string[] Marks = ["__folder_managed_by_vortex", ".__folder_managed_by_vortex", "__delete_if_empty"];
    private const int Biggest = 8_000_000; // with a hundred bytes for each file, no game has so many

    private readonly Dictionary<string, string> _sources = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILookup<string, string> _files;
    private readonly List<string> _folders = [];

    /// <param name="folders">Where to look for the lists.</param>
    public VortexLists(IEnumerable<string> folders)
    {
        foreach (var folder in folders.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
            foreach (var list in Directory.EnumerateFiles(folder, "vortex.deployment*.json"))
            {
                if (Read(list) is not { } files) { _folders.Add(folder); continue; } // it is still a list of what is in there
                foreach (var f in files)
                    if (f is { Path: not null, Source.Length: > 0 }) _sources[Path.Combine(folder, f.Target ?? "", f.Path).Replace('\\', Path.DirectorySeparatorChar)] = f.Source;
            }
        _files = _sources.ToLookup(s => s.Value, s => s.Key);
    }

    private static IReadOnlyList<Entry?>? Read(string list)
    {
        try { return new FileInfo(list).Length > Biggest ? null : SafeFile.Read<Contents>(list)?.Files; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Takes note of the folders that Vortex has made.</summary>
    /// <param name="shared">The ones for the mods of everybody. That it was the first to need them says nothing of what is in there.</param>
    public void Mark(IEnumerable<string> files, IReadOnlyList<string> shared) =>
        _folders.AddRange(files.Where(f => Marks.Contains(Path.GetFileName(f))).Select(f => Path.GetDirectoryName(f)!).Except(shared, StringComparer.OrdinalIgnoreCase));

    /// <summary>The mod that it says that a file is of, or null.</summary>
    public string? SourceOf(string file) => _sources.GetValueOrDefault(file);
    public IEnumerable<string> FilesOf(string? source) => source is null ? [] : _files[source];

    /// <summary>Also when it does not say of which mod.</summary>
    public bool HasPut(string file) => SourceOf(file) is not null || _folders.Any(d => file.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    /// <summary>Its lists and its marks are not part of any mod.</summary>
    public static bool IsOwn(string file) => Path.GetFileName(file) is var name && (Marks.Contains(name) || name.StartsWith("vortex.deployment", StringComparison.OrdinalIgnoreCase));

    /// <summary>Downloads from Nexus carry their number, their version and when they were uploaded after the name.</summary>
    public static string NameOf(string source) => Tail().Replace(source, "") is { Length: > 0 } name ? name[..Math.Min(name.Length, 100)] : source;
    [GeneratedRegex(@"-\d+(?:-v?\d\w*)*-\d{9,}")] private static partial Regex Tail();
}
