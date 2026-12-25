using System.Security.Cryptography;
using System.Text.Json.Serialization;
using SoraKami.Games;

namespace SoraKami.Mods;

public sealed record InstalledFile(string Path, string Sha256, bool ReplacedOriginal);
/// <param name="ModId">Id in the game's mods.json, or null for a mod the player brought.</param>
/// <param name="Skipped">What came with it and was not copied: programs, and settings that are not in the folder of the game.</param>
/// <param name="Complete">False while copying. If it stays so, the machine died half way.</param>
/// <param name="Folder">Where it went in, and what the paths of its files start from. Null in what was written before v0.1.5.</param>
/// <param name="Way">To that folder from the top of the game, if it was known. It is still so when Steam takes the game to another disk.</param>
/// <param name="Whole">Each of its files went in at one go. In what was written before v0.1.6 one may have been cut in half.</param>
public sealed record InstalledMod(
    string Id, string Name, DateTimeOffset Installed, IReadOnlyList<InstalledFile> Files, string? ModId = null, IReadOnlyList<string>? Skipped = null, bool Complete = true,
    string? Folder = null, string? Way = null, bool Whole = false)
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
        && At(mod) is var at && packed.All(f => Folders.Has(_game, Path.Combine(at, f.Path)));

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
            [.. byHand.Where(m => m.Mod is null).SelectMany(m => m.Files)], f => Has(ours, f));
    }

    /// <summary>Folder that has everything of the game, as far as it is known. It is written as the start of <see cref="_game"/>, which Steam may write with other capitals.</summary>
    private string Top => _top ??= Way(_game) is not null ? Path.GetFullPath(Path.GetRelativePath(_game, root!), _game) : Unreal.Is(_game) ? Unreal.Home(_game) : _game;
    private string? _top;
    private Places Places => _places ??= new(_game, Top);
    private Places? _places;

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
    }
    // Short, or a few long names would push the rest of the question out of the screen.
    private static string Some(IReadOnlyList<string> files) => files.Select(f => SafePath.Shown(Path.GetFileName(f), 60)).ToArray() is var names && names.Length > 6
        ? $"{string.Join(", ", names.Take(5))} y {names.Length - 5} más" : names.Length > 1 ? $"{string.Join(", ", names[..^1])} y {names[^1]}" : names[0];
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
        var here = known.Select(mod => (Mod: mod, Files: Places.Of(mod.Files, mod.Into ?? "").ToLookup(IsDoor)))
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
    private string At(InstalledMod mod) => Recorded(mod) ?? (Likely(mod) is var at && (mod.Folder is null || IsIn(at, mod)) ? at : mod.Folder);

    /// <summary>Where it was written down that it is, or null if there is nothing there any more.</summary>
    private string? Recorded(InstalledMod mod)
    {
        string[] all = [.. new[] { mod.Folder, root is null || mod.Way is null ? null : Path.GetFullPath(Path.Combine(root, mod.Way)) }.OfType<string>().Where(Directory.Exists)];
        return all.FirstOrDefault(f => IsIn(f, mod)) ?? all.FirstOrDefault();
    }

    /// <summary>Of the folders of this game that a mod can start from, the one that has the most of it. What is not as it went in may be of another mod.</summary>
    private string Likely(InstalledMod mod)
    {
        // This is asked all the time, also while playing, and reading a mod can take seconds: only when there are several to choose from.
        string[] some = [.. Places.Levels.Where(l => IsIn(l, mod))];
        return some.Length < 2 ? some.FirstOrDefault(_game)
            : some.MaxBy(l => mod.Files.Sum(f => Path.Combine(l, f.Path) is var file && !File.Exists(file) ? 0 : Hash(file) == f.Sha256 ? 2 : 1))!;
    }

    private static bool IsIn(string folder, InstalledMod mod, bool asItWent = false) =>
        mod.Files.Any(f => Path.Combine(folder, f.Path) is var file && (asItWent ? File.Exists(file) && Hash(file) == f.Sha256 : File.Exists(file) || File.Exists(SafeFile.Draft(file)))); // half a file is of when it was cut

    /// <summary>The folder that has it as it went in, or null. The game may have files of its own with the same names.</summary>
    private string? WhereIs(InstalledMod mod)
    {
        var files = mod.Files.ToLookup(f => Path.GetFileName(f.Path), StringComparer.OrdinalIgnoreCase);
        return Folders.Below(Path.GetFullPath(Directory.Exists(root) ? root : _game))
            .SelectMany(p => files[Path.GetFileName(p)].Where(f => Slashed(p).EndsWith($"/{Slashed(f.Path)}", StringComparison.OrdinalIgnoreCase) && Hash(p) == f.Sha256).Select(f => p[..^(f.Path.Length + 1)]))
            .FirstOrDefault();
    }

    private void Write(InstalledMod mod, string file = "mod.json") => SafeFile.Write(Path.Combine(store, mod.Id, file), mod);

    public void NotWhilePlaying() { if (gameIsOpen?.Invoke() == true) throw new ModException("Cierra el juego primero."); }

    /// <summary>What the player should agree to before installing it. Empty when there is nothing to ask.</summary>
    /// <param name="mod">Null for a mod the player brought.</param>
    /// <param name="choice">Which of the versions that it has, as <see cref="OtherDownload.Choice"/> says. Of a recommended one, always the one that is in no folder of its own.</param>
    /// <param name="ofThisGame">It comes from the page of this game on Nexus: there is no need to ask whether it is for another. But anybody can put there what they
    /// want, with the name of a recommended one too: all the code that it brings is told.</param>
    /// <exception cref="ModException">It cannot be installed, and what to do about it.</exception>
    public IReadOnlyList<string> Ask(GameProfile game, AntiCheatVerdict antiCheat, string archive, ModInfo? mod, string? choice = null, bool ofThisGame = false)
    {
        NotWhilePlaying();
        if (antiCheat.Blocked) throw new ModException(antiCheat.Text);
        var plan = Plan(ModArchive.List(archive), mod?.Into ?? "", mod?.Rename, mod is null ? choice : "");
        var targets = Set(plan.Files.Select(f => Path.Combine(plan.Folder, f.Target)));

        var rivals = mod?.ConflictsWith ?? [];
        var others = ByHand(game.Mods).Where(m => mod is null || m.Mod?.Id != mod.Id).ToArray();
        // One put by hand stops working when its door is replaced.
        bool Shut(string[] files) => files.Where(IsDoor).ToArray() is { Length: > 0 } doors && doors.All(d => Has(targets, d));
        var inTheWay = Installed().Where(m => rivals.Contains(m.ModId)).Select(m => m.Name).Concat(others.Where(m => rivals.Contains(m.Mod?.Id) && !Shut(m.Files)).Select(m => m.Mod!.Name));
        if (inTheWay.FirstOrDefault() is { } rival) throw new ModException($"No se puede usar junto a {rival}. Quita ese primero.");

        var found = Found(game.Mods);
        if (found.FirstOrDefault(m => m.Vortex && m.Files.Any(f => Has(targets, f))) is { } theirs && hasVortex?.Invoke() == true)
            throw new ModException($"Ocuparía el sitio de «{theirs.Name}», que ha puesto Vortex. Para quitarlo, {WithVortex}");

        // Libraries and scripts are code. Those of a recommended one are known, and what else came with it matters if the game loads it by itself.
        bool known = mod is not null && !ofThisGame;
        bool IsCode(string target) => Path.GetExtension(target).ToLowerInvariant() is var e && (e is ".asi" or ".addon" or ".addon32" or ".addon64" || e is ".dll" or ".lua" && (!known || IsDoor(Path.GetFileName(target)))
            || ofThisGame && e == ".pak" && Slashed(target).Contains("/LogicMods/", StringComparison.OrdinalIgnoreCase)); // those are programs too, that UE4SS runs
        string[] code = [.. plan.Files.Where(f => IsCode(f.Target)).Select(f => Path.GetFileName(f.Target)).Except(known ? mod!.Files.Select(f => Path.GetFileName(f)) : [], StringComparer.OrdinalIgnoreCase)];
        var ask = new List<string>();
        var brings = code.Length > 0 ? $"Trae {(known ? "también código que no esperaba" : "código, no solo datos")} ({Some(code)}): instálalo solo si te fías de quien lo hizo." : "";
        bool GoesIn(string folder) => plan.Files.Any(f => Slashed(f.Target).Contains($"/{folder}/", StringComparison.OrdinalIgnoreCase));
        if (mod is null && !ofThisGame) ask.Add($"No conozco este mod. ¿Seguro que es para {game.Name}?{(GoesIn("~mods") ? " Lo pondré en su carpeta «~mods»." : "")} {brings}".TrimEnd());
        else if (brings.Length > 0) ask.Add(brings);
        if (GoesIn("LogicMods") && Unreal.Ue4ss(_game) is null && !Unreal.BringsUe4ss(plan.Files.Select(f => f.Name)))
            ask.Add("Los mods de «LogicMods» suelen necesitar UE4SS, y no lo encuentro en este juego.");
        if (antiCheat.Text.Length > 0) ask.Add(antiCheat.Text);
        // One that is not known shows itself by its library or its packed file, and has more than that.
        var replaced = others.Concat(found.Where(m => m.Mod is null).Select(m => (m.Mod, Files: m.Files.ToArray())))
            .SelectMany(m => m.Files.Where(f => Has(targets, f)), (m, f) => (Mod: m.Mod?.Name ?? "otro mod", File: Path.GetFileName(f))).DistinctBy(r => r.File).ToArray();
        if (replaced.Length > 0)
            ask.Add($"Ocupará el sitio de {string.Join(" y ", replaced.Select(r => r.Mod).Distinct())}, que pusiste a mano ({Some([.. replaced.Select(r => r.File)])}). Si luego quitas este, volverá el tuyo.");
        return ask;
    }

    /// <summary>Of the files of a mod, the ones that the player wants.</summary>
    private IReadOnlyList<string> Chosen(IReadOnlyList<string> names, string? choice)
    {
        // Other managers of mods read here what to ask the player before copying.
        bool hasMenu = names.Any(n => n.EndsWith("fomod/ModuleConfig.xml", StringComparison.OrdinalIgnoreCase));
        names = [.. names.Where(n => !n.Split('/').Contains("fomod", StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase)]; // it may have the same file twice, and the last one stays
        if (names.Count > 0 && names.All(ModArchive.IsArchive)) throw new ModException("Trae otros archivos comprimidos. Descomprímelo en la misma carpeta de Descargas y los encontraré.");
        if (Versions.Of(names, _game) is { Count: > 0 } versions)
            return [.. versions.FirstOrDefault(v => v.Name == choice).Files ?? throw new ModException($"Trae {versions.Count} versiones, y solo hay que poner una. Descomprímelo tú y comprime solo la que quieras.")];
        return hasMenu ? throw new ModException("Trae opciones para elegir, y no sé enseñarlas. Descomprímelo tú y comprime solo lo que quieras.") : names;
    }

    /// <param name="Folder">What the targets start from.</param>
    private sealed record Copies(string Folder, IReadOnlyList<(string Name, string Target)> Files, IReadOnlyList<string> Skipped);

    /// <summary>Where each file of a mod goes, or why it cannot be installed. There may be one that it does not bring, and goes in empty.</summary>
    /// <param name="names">Files of the mod, with forward slashes.</param>
    private Copies Plan(IReadOnlyList<string> names, string into, IReadOnlyDictionary<string, string>? rename, string? choice)
    {
        names = Chosen(names, choice);
        bool unreal = Unreal.Is(_game);
        if (unreal && Unreal.Scripted(names) is { Count: > 0 } scripted)
        {
            if (Unreal.Ue4ss(_game) is null) throw new ModException("Es un mod de UE4SS, y no lo encuentro en este juego. Instala antes UE4SS.");
            // It only starts the ones that are in its list or have this file, whatever is in it.
            names = [.. names.Union(scripted.Select(m => $"{m}/enabled.txt"), StringComparer.OrdinalIgnoreCase)];
        }
        var all = names.Zip(Places.Of(names, into, rename, wrapped: true), (name, target) => (Name: name, Target: target)).ToArray();
        bool LeftOut(string target) => SafePath.IsProgram(target) || unreal && Unreal.IsSettings(target);
        var files = all.Where(f => !LeftOut(f.Target)).ToArray();
        string[] skipped = [.. all.Select(f => f.Target).Where(LeftOut).Select(f => Path.GetFileName(f))];
        if (files.Length == 0)
            throw new ModException(skipped.Length == 0 ? "El archivo no trae ningún mod."
                : skipped.All(SafePath.IsProgram) ? "Este archivo es un instalador, no un mod. No ejecuto programas."
                : "Trae ajustes del motor del juego, y esos no van en su carpeta. No los pongo: sigue los pasos de su página.");
        var folder = Places.Levels.First(l => files.All(f => Folders.Has(l, f.Target)));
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

    /// <param name="unpacked">Folder with the mod already extracted.</param>
    /// <param name="into">As in <see cref="ModInfo.Into"/>.</param>
    /// <param name="rename">Files that change name: from the one in the download to the one in the game.</param>
    /// <param name="choice">Which of the versions that it has, as <see cref="OtherDownload.Choice"/> says.</param>
    public InstalledMod Install(string name, string unpacked, string into = "", IReadOnlyDictionary<string, string>? rename = null, string? modId = null, string? choice = null)
    {
        NotWhilePlaying();
        if (!Directory.Exists(_game)) throw new ModException("No encuentro la carpeta del juego.");
        var (at, files, skipped) = Plan([.. Unpacked(unpacked).Select(f => Slashed(Path.GetRelativePath(unpacked, f)))], into, rename, modId is null ? choice : "");
        foreach (var missing in files.Select(f => Path.Combine(unpacked, f.Name)).Where(f => !File.Exists(f))) File.WriteAllText(missing, "");

        var id = Shelf.NewId(store);
        var dir = Path.Combine(store, id);
        var mod = new InstalledMod(id, name, DateTimeOffset.Now,
            [.. files.Select(f => new InstalledFile(f.Target, Hash(Path.Combine(unpacked, f.Name)), File.Exists(Places.Inside(f.Target, at))))],
            modId, skipped, Complete: false, at, Way(at), Whole: true);

        foreach (var f in mod.Files.Where(f => f.ReplacedOriginal)) SafeFile.Copy(Places.Inside(f.Path, at), Path.Combine(dir, "original", f.Path));
        Write(mod);
        try
        {
            foreach (var (file, target) in files) SafeFile.Copy(Path.Combine(unpacked, file), Places.Inside(target, at));
            mod = mod with { Complete = true };
            Write(mod);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Undo(mod, at);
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
        var (at, likely) = (Recorded(mod), Likely(mod));
        at ??= IsIn(likely, mod, asItWent: true) ? likely : mod is { Folder: null, Complete: false } ? null
            // Not even one is as it went in. It is still that mod, unless one that was cut makes it impossible to tell what somebody has changed.
            : WhereIs(mod) ?? ((mod.Complete || mod.Whole) && IsIn(likely, mod) ? likely : mod.Folder);
        // What v0.1.4 put does not say where. The program open last is only a guess, and it is of another game if there is nothing of what was replaced.
        if (at is null && Way(_game) is null && mod.Files.Any(f => f.ReplacedOriginal) && !IsIn(likely, mod))
            throw new ModException("No encuentro ese mod, así que no he tocado nada. Si su juego está en otro disco, conéctalo, abre el juego un momento y vuelve a probar.");
        at ??= likely;
        if (Directory.Exists(at))
        {
            foreach (var f in mod.Files.DistinctBy(f => Path.GetDirectoryName(f.Path))) Folders.NotThroughLinks(Places.Inside(f.Path, at), at);
            return Undo(mod, at);
        }
        if (!Directory.Exists(Path.GetPathRoot(at))) throw new ModException($"Ese mod está en un disco que ahora no veo ({Path.GetPathRoot(at)}). Conéctalo y prueba otra vez.");
        Forget(mod); // the game is no longer there
        return [];
    }

    private IReadOnlyList<string> Undo(InstalledMod mod, string at)
    {
        var dir = Path.Combine(store, mod.Id);
        var kept = new List<InstalledFile>();
        bool cut = mod is { Complete: false, Whole: false }; // then a file that nobody has changed looks as if somebody had
        try
        {
            // First the ones that only make room, and then from the last one that went in: that way each one fits, because it did then.
            foreach (var f in mod.Files.Reverse().OrderBy(f => f.ReplacedOriginal))
            {
                var full = Places.Inside(f.Path, at);
                var original = Path.Combine(dir, "original", f.Path);
                SafeFile.Remove(SafeFile.Draft(full)); // the one that was being copied when it was cut
                var now = File.Exists(full) ? Hash(full) : null;
                // Removing it was interrupted, or Windows did not even let it be replaced. It would not let it be put back either.
                if (f.ReplacedOriginal && now is not null && now == Hash(original)) continue;
                if (!cut && now is not null && now != f.Sha256) { kept.Add(f); continue; }
                if (f.ReplacedOriginal) SafeFile.Copy(original, full);
                else { SafeFile.Remove(full); Folders.DeleteEmptyParents(full, at); }
            }
            if (!Directory.Exists(at)) throw new DirectoryNotFoundException(at); // its card is out, and what seems to be gone is in there
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (mod.Complete) Write(mod with { Complete = false, Whole = true });
            throw new ModException($"Se ha quedado a medias. Cierra el juego, mira que su disco esté conectado y tenga sitio, y pulsa «Quitar». Detalle técnico: {e.Message}");
        }
        // Keep the saved originals if anything was skipped: they may still be needed.
        if (kept.Count > 0) Forget(mod with { Files = kept });
        else
        {
            File.Delete(Path.Combine(dir, "mod.json")); // before what it replaced, or it could never be taken out
            Folders.Delete(dir);
        }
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
