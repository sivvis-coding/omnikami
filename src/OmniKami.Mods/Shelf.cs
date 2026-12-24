using System.Text.Json.Serialization;
using OmniKami.Games;

namespace OmniKami.Mods;

/// <summary>A mod that has been taken out of the game and is kept, to be able to give it back.</summary>
/// <param name="ModId">Id in the game's mods.json, or null when it is none of those.</param>
/// <param name="Top">Folder that the paths of its files start from.</param>
/// <param name="OfSteam">It is the one where Steam has the game, and Steam can take it to another disk.</param>
/// <param name="Complete">False while it moves. If it stays so, the machine died half way.</param>
public sealed record AwayMod(string Id, string Name, DateTimeOffset Taken, string? ModId, string Top, bool OfSteam, bool Complete)
{
    /// <summary>The ones that are kept, whatever the record claims.</summary>
    [JsonIgnore] public IReadOnlyList<string> Files { get; init; } = [];
}

/// <summary>
/// Where the mods that are taken out of a game wait. Every file is whole at all times, in the game or here, and
/// what is here says by itself where it goes.
/// </summary>
/// <param name="store">Private folder for the mods of that game.</param>
/// <param name="top">Folder that has everything of the game, as far as it is known.</param>
/// <param name="ofSteam">It is Steam who says so.</param>
internal sealed class Shelf(string store, string top, bool ofSteam)
{
    private readonly string _store = Path.GetFullPath(store), _top = Path.GetFullPath(top);

    /// <summary>On the same disk a file only changes its name. To another one it has to be copied and then deleted.</summary>
    internal Func<string, string, bool> SameDisk { get; init; } = (a, b) => string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>The last one first.</summary>
    public IReadOnlyList<AwayMod> All() => !Directory.Exists(_store) ? [] :
        [.. Directory.GetDirectories(_store).Select(Read).Where(m => m.Files.Count > 0).OrderByDescending(m => m.Taken)];

    private static string Record(string dir) => Path.Combine(dir, "away.json");
    private static string Kept(string dir) => Path.Combine(dir, "files");
    // Half a file is not one: the whole one is still in the game.
    private static string[] In(string dir) => [.. Below(Kept(dir)).Where(f => !SafeFile.IsDraft(f)).Select(f => f[(Kept(dir).Length + 1)..]).Order(StringComparer.Ordinal)];

    private AwayMod Read(string dir)
    {
        var mod = SafeFile.Read<AwayMod>(Record(dir)) is { Name: not null, Top: not null } known ? known
            : new("", "Un mod que quitaste", Directory.GetCreationTime(dir), null, _top, ofSteam, Complete: false);
        return mod with { Id = Path.GetFileName(dir), Files = In(dir) };
    }

    /// <param name="files">With their paths from the top of the game.</param>
    /// <exception cref="ModException">The game is as it was, unless it says something else.</exception>
    public void Take(string name, string? modId, IReadOnlyList<string> files)
    {
        var mod = new AwayMod($"{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}", name, DateTimeOffset.Now, modId, _top, ofSteam, Complete: false);
        var dir = Path.Combine(_store, mod.Id);
        foreach (var f in files) NotThroughLinks(Path.Combine(_top, f), _top);
        SafeFile.Write(Record(dir), mod);
        try { Move([.. files.Select(f => (Path.Combine(_top, f), Path.Combine(Kept(dir), f)))]); }
        catch (ModException) when (In(dir).Length == 0) { Directory.Delete(dir, recursive: true); throw; }
        foreach (var f in files) DeleteEmptyParents(Path.Combine(_top, f), _top);
        SafeFile.Write(Record(dir), mod with { Complete = true });
    }

    /// <param name="owner">The mod installed from here that a file is of, or null.</param>
    /// <exception cref="ModException">It is still here, unless it says something else.</exception>
    public void GiveBack(AwayMod mod, Func<string, string?> owner)
    {
        var dir = Path.Combine(_store, mod.Id);
        var home = !mod.OfSteam ? mod.Top : ofSteam ? _top : null;
        if (!Directory.Exists(home)) throw new ModException($"No encuentro la carpeta del juego. Ábrelo una vez y vuelve a intentarlo. Lo tengo guardado en {Kept(dir)}.");
        var files = mod.Files.Select(f => (From: Path.Combine(Kept(dir), f), To: Path.Combine(home, f))).ToArray();
        foreach (var (from, to) in files)
        {
            NotThroughLinks(to, home);
            if (owner(to) is { } other) throw new ModException($"En su sitio está «{other}». Quita ese primero.");
            if (File.Exists(to) && !Same(from, to)) throw new ModException($"En su sitio hay otro {Path.GetFileName(to)}, y no lo piso. Quita primero el mod que lo trae.");
        }
        SafeFile.Write(Record(dir), mod with { Complete = false });
        // One that is already there was on its way when the machine died.
        try { Move([.. files.Where(f => !File.Exists(f.To))]); }
        catch (ModException) when (In(dir).Length == files.Length)
        {
            foreach (var (_, to) in files) DeleteEmptyParents(to, home);
            SafeFile.Write(Record(dir), mod);
            throw;
        }
        Directory.Delete(dir, recursive: true);
    }

    /// <summary>All of them or none.</summary>
    private void Move((string From, string To)[] files)
    {
        if (files.Length > 0 && !SameDisk(files[0].From, files[0].To))
        {
            var (need, free) = (files.Sum(f => new FileInfo(f.From).Length), Free(files[0].To));
            if (need > free) throw new ModException($"No cabe: ocupa {need / 1e9:0.#} GB, y en {Path.GetPathRoot(files[0].To)} quedan {free / 1e9:0.#}.");
        }
        int done = 0;
        try { for (; done < files.Length; done++) Move(files[done].From, files[done].To); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { for (; done > 0; done--) Move(files[done - 1].To, files[done - 1].From); }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException)
            {
                throw new ModException($"Se ha quedado a medias. Cierra el juego y pulsa «Devolver». Detalle técnico: {again.Message}");
            }
            throw new ModException($"No he podido, y lo he dejado como estaba. ¿Está abierto el juego? Detalle técnico: {e.Message}");
        }
    }

    private void Move(string from, string to)
    {
        if (SameDisk(from, to))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(from, to);
            return;
        }
        SafeFile.Copy(from, to);
        try { SafeFile.Remove(from); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SafeFile.Remove(to); throw; }
    }

    private static long Free(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace; }
        catch (ArgumentException) { return long.MaxValue; } // on the network nobody knows
    }

    private static bool Same(string a, string b) => new FileInfo(a).Length == new FileInfo(b).Length && ModInstaller.Hash(a) == ModInstaller.Hash(b);

    /// <summary>Folders that are links may lead to the files of another game, or of anything.</summary>
    internal static void NotThroughLinks(string file, string top)
    {
        for (var d = Path.GetDirectoryName(file)!; d.Length > top.Length; d = Path.GetDirectoryName(d)!)
            if (Directory.Exists(d) && File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint))
                throw new ModException($"«{Path.GetFileName(d)}» es un enlace a otra carpeta, y no toco lo que hay ahí.");
    }

    /// <summary>Every file below, without going through links.</summary>
    internal static IEnumerable<string> Below(string folder) => !Directory.Exists(folder) ? [] :
        new System.IO.Enumeration.FileSystemEnumerable<string>(folder, (ref System.IO.Enumeration.FileSystemEntry e) => e.ToFullPath(),
            new() { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true })
        {
            ShouldIncludePredicate = (ref System.IO.Enumeration.FileSystemEntry e) => !e.IsDirectory,
            ShouldRecursePredicate = (ref System.IO.Enumeration.FileSystemEntry e) => !e.Attributes.HasFlag(FileAttributes.ReparsePoint),
        };

    internal static void DeleteEmptyParents(string file, string top)
    {
        for (var d = Path.GetDirectoryName(file)!; d.Length > top.Length; d = Path.GetDirectoryName(d)!)
        {
            if (!Directory.Exists(d)) continue;
            if (Directory.EnumerateFileSystemEntries(d).Any()) return;
            try { Directory.Delete(d); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // somebody is in it, and it does no harm
        }
    }
}
