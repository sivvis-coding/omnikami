using System.Security.Cryptography;
using System.Text.Json.Serialization;
using OmniKami.Games;

namespace OmniKami.Mods;

public sealed record InstalledFile(string Path, string Sha256, bool ReplacedOriginal);
/// <param name="ModId">Id in the game's mods.json, or null for a mod the player brought.</param>
/// <param name="Skipped">Programs that came with it and were not copied.</param>
/// <param name="Complete">False while copying. If it stays so, the machine died half way.</param>
/// <param name="Folder">Where it went in, and what the paths of its files start from. Null in what was written before v0.1.5.</param>
/// <param name="Way">To that folder from the top of the game, if it was known. It is still so when Steam takes the game to another disk.</param>
public sealed record InstalledMod(
    string Id, string Name, DateTimeOffset Installed, IReadOnlyList<InstalledFile> Files, string? ModId = null, IReadOnlyList<string>? Skipped = null, bool Complete = true,
    string? Folder = null, string? Way = null)
{
    /// <summary>It is where the game does not look: until v0.1.5 everything went next to the program.</summary>
    [JsonIgnore] public bool Lost { get; init; }
}
public sealed class ModException(string message) : PlayerException(message);

/// <summary>
/// Copies a mod into the game folder and can take it out again. Every file it replaces is saved
/// first, and the record is written before touching the game, so an interrupted install can be undone.
/// </summary>
/// <param name="gameDir">Folder of the game's executable.</param>
/// <param name="store">Private folder for records and saved originals.</param>
/// <param name="gameIsOpen">Asked right before touching the game.</param>
/// <param name="root">Top folder of the game, when it is known.</param>
/// <param name="hasVortex">Whether that other mod manager is here, to take out what it has put.</param>
public sealed class ModInstaller(string gameDir, string store, Func<bool>? gameIsOpen = null, string? root = null, Func<bool>? hasVortex = null)
{
    private readonly string _game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDir));

    /// <summary>To a folder of the game from the top one, or null if that is not known.</summary>
    private string? Way(string folder) => root is not null && Path.GetRelativePath(root, folder) is var way && !Path.IsPathRooted(way) && way.Split('/', '\\')[0] != ".." ? way : null;

    public IReadOnlyList<InstalledMod> Installed() => [.. Records("mod.json").OfType<InstalledMod>().OrderBy(m => m.Installed).Select(m => m with { Lost = IsLost(m) })];

    private bool IsLost(InstalledMod mod) => mod.Files.Where(f => Unreal.IsPacked(f.Path)).ToArray() is { Length: > 0 } packed && Unreal.Is(_game)
        && packed.All(f => IsBelow(_game, Path.Combine(At(mod), f.Path)));

    /// <summary>How many records cannot be read. Their mods are still in the game, but only the player can take them out.</summary>
    public int Damaged => Records("mod.json").Count(m => m is null);

    // Windows programs load these from their own folder if they find them there, which is how most mods get in. Games bring none.
    private static readonly string[] Doors =
        ["dinput8.dll", "dxgi.dll", "version.dll", "winmm.dll", "dwmapi.dll", "dsound.dll", "d3d11.dll", "d3d12.dll", "winhttp.dll", "wininet.dll"];
    internal static bool IsDoor(string path) => Doors.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Names of the mods that this app did not put there, for the history: the known ones by theirs, and the rest by those of their
    /// files, so that a new one can be told from the ones that were there. Asked when a game opens, so it looks at little.
    /// </summary>
    public IReadOnlyList<string> NamesByHand(IReadOnlyList<ModInfo> known) =>
        [.. ByHand(known).SelectMany(m => m.Mod is { } mod ? [mod.Name] : m.Files.Select(f => Path.GetFileName(f)))];

    /// <summary>The mods that this app did not put there, each with everything that goes with it.</summary>
    public IReadOnlyList<FoundMod> Found(IReadOnlyList<ModInfo> known)
    {
        if (!Directory.Exists(_game)) return [];
        var byHand = ByHand(known);
        var ours = Set(Files("mod.json").Select(f => f.Path));
        return new FoundMods(_game, Top).Tell([.. byHand.Where(m => m.Mod is not null).Select(m => (m.Mod!, m.Files))],
            [.. byHand.Where(m => m.Mod is null).SelectMany(m => m.Files).Where(f => Path.GetDirectoryName(f) == _game)], f => Has(ours, f));
    }

    /// <summary>Folder that has everything of the game, as far as it is known. It is written as the start of <see cref="_game"/>, which Steam may write with other capitals.</summary>
    private string Top => _top ??= Path.GetFullPath(Path.Combine(_game, Way(_game) is not null ? Path.GetRelativePath(_game, root!) : Unreal.Is(_game) ? Path.Combine("..", "..") : "."));
    private string? _top;

    /// <summary>What the player should agree to before one is taken out.</summary>
    /// <exception cref="ModException">It cannot be taken out from here, and what to do about it.</exception>
    public string AskOut(FoundMod mod)
    {
        NotWhilePlaying();
        if (mod.Vortex && hasVortex?.Invoke() == true) throw new ModException($"Lo ha puesto Vortex. Para quitarlo, {WithVortex}");
        if (mod.Files.Any(f => SafePath.Inside(Top, f) is null || !File.Exists(f))) throw new ModException("Ha cambiado desde que lo miré. Míralo otra vez.");
        foreach (var f in mod.Files) Folders.NotThroughLinks(f, Top);
        return string.Join(" ", new[]
        {
            $"Sacaré del juego {Some(mod.Files)}. Lo guardo, y con «Devolver» vuelve a su sitio.",
            mod.Unsure.Count > 0 ? $"Puede ser de otro mod: {Some(mod.Unsure)}." : null,
            mod.Elsewhere > 0 ? $"También tiene ficheros en otras carpetas del juego ({mod.Elsewhere}), y esos no los toco." : null,
            mod.Files.All(IsDoor) ? "Si el juego deja de abrirse, devuélvelo." : null,
            "No sé qué había antes. Si falta algo, repara el juego desde su tienda: en Steam, «Verificar integridad de los archivos».",
        }.OfType<string>());

        static string Some(IReadOnlyList<string> files) => files.Select(f => Path.GetFileName(f)).ToArray() is var names && names.Length > 6
            ? $"{string.Join(", ", names.Take(5))} y {names.Length - 5} más" : names.Length > 1 ? $"{string.Join(", ", names[..^1])} y {names[^1]}" : names[0];
    }
    public const string WithVortex = "abre Vortex, desactívalo y pulsa «Deploy Mods».";

    /// <summary>Takes out one that this app did not put there, and keeps it.</summary>
    public void TakeOut(FoundMod mod)
    {
        AskOut(mod); // things may have changed since
        Shelf.Take(mod.Name, mod.Mod?.Id, [.. mod.Files.Select(f => f[(Top.Length + 1)..])]);
    }

    /// <summary>The ones that were taken out that way, the last one first.</summary>
    public IReadOnlyList<AwayMod> Away() => Shelf.All();

    public void GiveBack(string id)
    {
        NotWhilePlaying();
        var ours = Files("mod.json").ToLookup(f => f.Path, f => f.Mod.Name, StringComparer.OrdinalIgnoreCase);
        Shelf.GiveBack(Away().FirstOrDefault(m => m.Id == id) ?? throw new ModException("Ese mod ya no está guardado."), f => ours[f].FirstOrDefault());
    }

    private Shelf Shelf => new(store, Top, ofSteam: Way(_game) is not null);

    /// <summary>Ids of the ones in <paramref name="known"/> that are in the game, whoever put them there. Asked all the time, so it does not look for others.</summary>
    public IReadOnlyList<string> Present(IReadOnlyList<ModInfo> known) =>
        [.. Installed().Select(m => m.ModId).Concat(ByHand(known, others: false).Select(m => m.Mod?.Id)).OfType<string>()];

    /// <summary>The ones in <paramref name="known"/>, and one more entry with whatever else looks like a mod. All with whole paths.</summary>
    private IReadOnlyList<(ModInfo? Mod, string[] Files)> ByHand(IReadOnlyList<ModInfo> known, bool others = true)
    {
        if (!Directory.Exists(_game)) return [];
        var ours = Set(Files("mod.json").Select(f => f.Path));
        bool There(string file) => !Has(ours, file) && File.Exists(file);
        // What stayed behind when a mod was removed had been changed. If it is as it came, the player has put it back.
        var removed = Files("removed.json").ToLookup(f => Slashed(f.Path), f => f.Sha256, StringComparer.OrdinalIgnoreCase);
        bool StayedBehind(string file) => removed[Slashed(file)].Any(sha => sha != Hash(file));

        // Its own files say which one it is, unless they only stayed behind.
        var here = known.Select(mod => (Mod: mod, Files: Targets(mod.Files, mod.Into ?? "").Select(f => f.Target).ToLookup(IsDoor)))
            .Where(m => m.Files[false].All(There) && !m.Files[false].All(StayedBehind)).ToArray();
        var doors = Doors.Select(d => Path.Combine(_game, d)).Where(There).ToArray();
        var free = doors.Except(here.SelectMany(m => m.Files[true]), StringComparer.OrdinalIgnoreCase).ToArray();
        var found = new List<(ModInfo?, string[])>();
        foreach (var (mod, files) in here)
        {
            string[] door = [.. files[true]], open = [.. door.Where(There)];
            // Without a door it does nothing. It may have come in through another one, but not if its own is now of a mod from here.
            if (door.Length > 0 && open.Length == 0 && !door.Any(d => Has(ours, d))) open = free;
            if (door.Length > 0 && open.Length == 0) continue;
            found.Add((mod, [.. files[false], .. open]));
        }
        if (!others) return found;

        // Old games have .asi files of their own, for the sound. Only a door makes them a mod.
        var plugins = Doors.Any(d => File.Exists(Path.Combine(_game, d))) ? Directory.EnumerateFiles(_game, "*.asi") : [];
        var named = Set(found.SelectMany(m => m.Item2));
        var rest = doors.Concat(plugins).Concat(UnrealMods()).Where(f => !Has(ours, f) && !Has(named, f)).ToArray();
        if (rest.Length > 0) found.Add((null, rest));
        return found;
    }

    private IEnumerable<string> UnrealMods() => Unreal.ForMods(_game).SelectMany(Folders.Below).Where(f => Path.GetExtension(f).Equals(".pak", StringComparison.OrdinalIgnoreCase))
        .Order(StringComparer.OrdinalIgnoreCase);

    private IEnumerable<InstalledMod?> Records(string file) =>
        !Directory.Exists(store) ? [] : Directory.GetDirectories(store).Select(d => Path.Combine(d, file)).Where(File.Exists).Select(Read);

    /// <summary>The files of all of them, with their whole paths.</summary>
    private IEnumerable<(InstalledMod Mod, string Path, string Sha256)> Files(string record) =>
        Records(record).OfType<InstalledMod>().SelectMany(m => At(m) is var at ? m.Files.Select(f => (m, Path.Combine(at, f.Path), f.Sha256)) : []);

    private static InstalledMod? Read(string record)
    {
        // The folder says which one it is, whatever the record claims.
        return SafeFile.Read<InstalledMod>(record) is { Files: not null, Name: not null } m ? m with { Id = Path.GetFileName(Path.GetDirectoryName(record))! } : null;
    }

    /// <summary>Where it is. Some games have several programs, and there are games twice on the same disk: the one open last says nothing.</summary>
    private string At(InstalledMod mod) => Recorded(mod) ?? Bases.FirstOrDefault(f => IsIn(f, mod)) ?? mod.Folder ?? _game;

    /// <summary>Where it was written down that it is, or null if there is nothing there any more.</summary>
    private string? Recorded(InstalledMod mod)
    {
        string[] all = [.. new[] { mod.Folder, root is null || mod.Way is null ? null : Path.GetFullPath(Path.Combine(root, mod.Way)) }.OfType<string>().Where(Directory.Exists)];
        return all.FirstOrDefault(f => IsIn(f, mod)) ?? all.FirstOrDefault();
    }

    /// <summary>The folders that a mod can start from: the smallest one that has all of it.</summary>
    private string[] Bases => Unreal.Is(_game) ? [_game, Unreal.Home(_game), Top] : [_game];

    private static bool IsIn(string folder, InstalledMod mod, bool asItWent = false) =>
        mod.Files.Any(f => Path.Combine(folder, f.Path) is var file && File.Exists(file) && (!asItWent || Hash(file) == f.Sha256));

    /// <summary>The folder that has it as it went in, or null. The game may have files of its own with the same names.</summary>
    private string? WhereIs(InstalledMod mod)
    {
        var files = mod.Files.ToLookup(f => Path.GetFileName(f.Path), StringComparer.OrdinalIgnoreCase);
        return Folders.Below(Path.GetFullPath(Directory.Exists(root) ? root : _game))
            .SelectMany(p => files[Path.GetFileName(p)].Where(f => Slashed(p).EndsWith($"/{Slashed(f.Path)}", StringComparison.OrdinalIgnoreCase) && Hash(p) == f.Sha256).Select(f => p[..^(f.Path.Length + 1)]))
            .FirstOrDefault();
    }

    private void Write(InstalledMod mod, string file = "mod.json") => SafeFile.Write(Path.Combine(store, mod.Id, file), mod);

    private void NotWhilePlaying() { if (gameIsOpen?.Invoke() == true) throw new ModException("Cierra el juego primero."); }

    /// <summary>What the player should agree to before installing it. Empty when there is nothing to ask.</summary>
    /// <param name="mod">Null for a mod the player brought.</param>
    /// <param name="choice">Which of the versions that it has, as <see cref="OtherDownload.Choice"/> says.</param>
    /// <exception cref="ModException">It cannot be installed, and what to do about it.</exception>
    public IReadOnlyList<string> Ask(GameProfile game, AntiCheatVerdict antiCheat, string archive, ModInfo? mod, string? choice = null)
    {
        NotWhilePlaying();
        if (antiCheat.Blocked) throw new ModException(antiCheat.Text);
        var plan = Plan(ModArchive.List(archive), mod?.Into ?? "", mod?.Rename, choice);
        var targets = Set(plan.Files.Select(f => Path.Combine(plan.Folder, f.Target)));

        var rivals = mod?.ConflictsWith ?? [];
        var others = ByHand(game.Mods).Where(m => mod is null || m.Mod?.Id != mod.Id).ToArray();
        // One put by hand stops working when its door is replaced.
        bool Shut(string[] files) => files.Where(IsDoor).ToArray() is { Length: > 0 } doors && doors.All(d => Has(targets, d));
        var inTheWay = Installed().Where(m => rivals.Contains(m.ModId)).Select(m => m.Name).Concat(others.Where(m => rivals.Contains(m.Mod?.Id) && !Shut(m.Files)).Select(m => m.Mod!.Name));
        if (inTheWay.FirstOrDefault() is { } rival) throw new ModException($"No se puede usar junto a {rival}. Quita ese primero.");

        var ask = new List<string>();
        if (mod is null) ask.Add($"No conozco este mod. ¿Seguro que es para {game.Name}?{(plan.Files.Any(f => Slashed(f.Target).Contains("/~mods/")) ? " Lo pondré en su carpeta «~mods»." : "")}");
        if (antiCheat.Text.Length > 0) ask.Add(antiCheat.Text);
        var replaced = others.SelectMany(m => m.Files.Where(f => Has(targets, f)), (m, f) => (Mod: m.Mod?.Name ?? "otro mod", File: Path.GetFileName(f))).ToArray();
        if (replaced.Length > 0)
            ask.Add($"Ocupará el sitio de {string.Join(" y ", replaced.Select(r => r.Mod).Distinct())}, que pusiste a mano ({string.Join(", ", replaced.Select(r => r.File).Distinct().Take(4))}). Si luego quitas este, volverá el tuyo.");
        return ask;
    }

    /// <param name="Folder">What the targets start from.</param>
    private sealed record Copies(string Folder, IReadOnlyList<(string Name, string Target)> Files, IReadOnlyList<string> Skipped);

    /// <summary>Where each file of a mod goes, or why it cannot be installed.</summary>
    /// <param name="names">Files of the mod, with forward slashes.</param>
    private Copies Plan(IReadOnlyList<string> names, string into, IReadOnlyDictionary<string, string>? rename, string? choice)
    {
        names = [.. names.Distinct(StringComparer.OrdinalIgnoreCase)]; // an archive may have the same file twice, and the last one stays
        if (Unreal.Is(_game) && Unreal.Choices(names) is { Count: > 0 } choices)
            names = [.. choices.FirstOrDefault(c => c.Name == choice).Files ?? throw new ModException($"Trae {choices.Count} versiones, y solo hay que poner una. Descomprímelo tú y comprime solo la que quieras.")];
        // Archives often wrap everything in one folder named after the mod. Skip it, unless the game has that folder.
        int cut = 0;
        while (names.Count > 0 && names[0].IndexOf('/', cut) is > 0 and var end && !Directory.Exists(Path.Combine(_game, names[0][cut..end]))
               && names.All(n => string.Compare(n, 0, names[0], 0, end + 1, StringComparison.OrdinalIgnoreCase) == 0))
            cut = end + 1;
        var all = Targets(names, into, rename, cut);
        var files = all.Where(f => !SafePath.IsProgram(f.Target)).ToArray();
        string[] skipped = [.. all.Select(f => f.Target).Where(SafePath.IsProgram).Select(f => Path.GetFileName(f))];
        if (files.Length == 0)
            throw new ModException(skipped.Length > 0 ? "Este archivo es un instalador, no un mod. No ejecuto programas." : "El archivo no trae ningún fichero.");
        var folder = Bases.First(b => files.All(f => IsBelow(b, f.Target)));
        foreach (var f in files.DistinctBy(f => Path.GetDirectoryName(f.Target))) Folders.NotThroughLinks(f.Target, folder);
        files = [.. files.Select(f => (f.Name, Path.GetRelativePath(folder, f.Target)))];
        if (files.GroupBy(f => f.Target, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new ModException($"Trae dos veces {twice.Key}, y no sé cuál poner. Descomprímelo tú y comprime solo lo que quieras.");

        // Two mods never share a file: removing one would break the other.
        var owners = Files("mod.json").ToLookup(f => Slashed(f.Path), f => f.Mod.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var (_, target) in files)
            if (owners[Slashed(Path.Combine(folder, target))].FirstOrDefault() is { } owner) throw new ModException($"Choca con «{owner}»: los dos traen {target}. Quita ese primero.");
        return new(folder, files, skipped);
    }

    /// <summary>The whole path where each file of a mod goes.</summary>
    /// <param name="cut">How much of their names is only what they come wrapped in.</param>
    private IReadOnlyList<(string Name, string Target)> Targets(IReadOnlyList<string> names, string into, IReadOnlyDictionary<string, string>? rename = null, int cut = 0)
    {
        var places = into.Length == 0 && Unreal.Is(_game) ? Unreal.Places(_game, names, cut) : _ => null;
        return [.. names.Select(n => (n, places(n) is var (folder, path) ? Plain(path, folder) : Plain(Path.Combine(into, Renamed(n[cut..], rename)), _game)))];
    }

    /// <param name="unpacked">Folder with the mod already extracted.</param>
    /// <param name="into">Subfolder of the game where it goes; empty for next to the executable.</param>
    /// <param name="rename">Files that change name: from the one in the download to the one in the game.</param>
    /// <param name="choice">Which of the versions that it has, as <see cref="OtherDownload.Choice"/> says.</param>
    public InstalledMod Install(string name, string unpacked, string into = "", IReadOnlyDictionary<string, string>? rename = null, string? modId = null, string? choice = null)
    {
        NotWhilePlaying();
        if (!Directory.Exists(_game)) throw new ModException("No encuentro la carpeta del juego.");
        var (at, files, skipped) = Plan([.. Unpacked(unpacked).Select(f => Slashed(Path.GetRelativePath(unpacked, f)))], into, rename, choice);

        var id = $"{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}";
        var dir = Path.Combine(store, id);
        var mod = new InstalledMod(id, name, DateTimeOffset.Now,
            [.. files.Select(f => new InstalledFile(f.Target, Hash(Path.Combine(unpacked, f.Name)), File.Exists(Inside(f.Target, at))))],
            modId, skipped, Complete: false, at, Way(at));

        foreach (var f in mod.Files.Where(f => f.ReplacedOriginal)) SafeFile.Copy(Inside(f.Path, at), Path.Combine(dir, "original", f.Path));
        Write(mod);
        try
        {
            foreach (var (file, target) in files) SafeFile.Copy(Path.Combine(unpacked, file), Inside(target, at));
            mod = mod with { Complete = true };
            Write(mod);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Undo(mod, at, force: true);
            throw new ModException($"No he podido copiar el mod y lo he dejado todo como estaba. ¿Hay espacio en el disco? ¿Está el juego abierto? Detalle técnico: {e.Message}");
        }
        return mod;
    }

    /// <summary>Returns files left in place because something else, such as a game update, changed them.</summary>
    public IReadOnlyList<string> Uninstall(string id)
    {
        NotWhilePlaying();
        var mod = Installed().FirstOrDefault(m => m.Id == id) ?? throw new ModException("Ese mod ya no está.");
        // One that was never finished has files cut in half, which look as if somebody had changed them.
        var at = Recorded(mod) ?? Bases.FirstOrDefault(f => IsIn(f, mod, asItWent: true)) ?? (mod is { Folder: null, Complete: false } ? null : WhereIs(mod) ?? mod.Folder);
        // What v0.1.4 put does not say where. The program open last is only a guess, and it is of another game if there is nothing of what was replaced.
        if (at is null && Way(_game) is null && mod.Files.Any(f => f.ReplacedOriginal) && !Bases.Any(f => IsIn(f, mod)))
            throw new ModException("No encuentro ese mod, así que no he tocado nada. Si su juego está en otro disco, conéctalo, abre el juego un momento y vuelve a probar.");
        at ??= At(mod);
        if (Directory.Exists(at)) return Undo(mod, at, force: !mod.Complete);
        if (!Directory.Exists(Path.GetPathRoot(at))) throw new ModException($"Ese mod está en un disco que ahora no veo ({Path.GetPathRoot(at)}). Conéctalo y prueba otra vez.");
        Forget(mod); // the game is no longer there
        return [];
    }

    private IReadOnlyList<string> Undo(InstalledMod mod, string at, bool force)
    {
        var dir = Path.Combine(store, mod.Id);
        var kept = new List<InstalledFile>();
        foreach (var f in mod.Files)
        {
            var full = Inside(f.Path, at);
            var original = Path.Combine(dir, "original", f.Path);
            if (!force && File.Exists(full) && Hash(full) is var now && now != f.Sha256)
            {
                // It may be the original already, if removing it was interrupted.
                if (!f.ReplacedOriginal || now != Hash(original)) kept.Add(f);
                continue;
            }
            if (force) SafeFile.Remove(SafeFile.Draft(full)); // the one that was being copied
            if (f.ReplacedOriginal) SafeFile.Copy(original, full);
            else { SafeFile.Remove(full); Folders.DeleteEmptyParents(full, at); }
        }
        // Keep the saved originals if anything was skipped: they may still be needed.
        if (kept.Count == 0) Directory.Delete(dir, recursive: true); else Forget(mod with { Files = kept });
        return [.. kept.Select(f => f.Path)];
    }

    /// <summary>It leaves the list, and what it replaced is kept.</summary>
    private void Forget(InstalledMod mod)
    {
        Write(mod, "removed.json");
        File.Delete(Path.Combine(store, mod.Id, "mod.json"));
    }

    private static IEnumerable<string> Unpacked(string root)
    {
        foreach (var e in new DirectoryInfo(root).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
        {
            // A link could point anywhere on the disk.
            if (e.LinkTarget is not null) throw new ModException($"El archivo trae un enlace ({e.Name}). No lo instalo.");
            if (e is FileInfo) yield return e.FullName;
        }
    }

    private static string Inside(string relative, string folder) => SafePath.Inside(folder, relative) ?? throw new ModException($"El mod intenta salir de la carpeta del juego ({relative}).");

    // The name that Windows will really use, so that "x.exe." or "a/./b" cannot pass for something else.
    private string Plain(string relative, string folder)
    {
        if (relative.Contains(':')) throw new ModException($"El mod trae un nombre no permitido ({relative}).");
        return Inside(Path.GetRelativePath(Top, Inside(relative, folder)), Top).TrimEnd('.', ' ');
    }

    private static string Renamed(string path, IReadOnlyDictionary<string, string>? rename) =>
        rename?.FirstOrDefault(r => Slashed(r.Key).Equals(path, StringComparison.OrdinalIgnoreCase)).Value ?? path;

    private static bool IsBelow(string folder, string file) => file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // Windows takes both slashes and does not tell capitals apart.
    private static string Slashed(string path) => path.Replace('\\', '/');
    private static HashSet<string> Set(IEnumerable<string> paths) => new(paths.Select(Slashed), StringComparer.OrdinalIgnoreCase);
    private static bool Has(HashSet<string> set, string path) => set.Contains(Slashed(path));

    internal static string Hash(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s));
    }
}
