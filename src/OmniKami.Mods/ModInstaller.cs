using System.Security.Cryptography;
using OmniKami.Games;

namespace OmniKami.Mods;

public sealed record InstalledFile(string Path, string Sha256, bool ReplacedOriginal);
/// <param name="ModId">Id in the game's mods.json, or null for a mod the player brought.</param>
/// <param name="Skipped">Programs that came with it and were not copied.</param>
/// <param name="Complete">False while copying. If it stays so, the machine died half way.</param>
public sealed record InstalledMod(
    string Id, string Name, DateTimeOffset Installed, IReadOnlyList<InstalledFile> Files, string? ModId = null, IReadOnlyList<string>? Skipped = null, bool Complete = true);
/// <param name="ModId">Id in the game's mods.json, or null when it is not one of those.</param>
public sealed record FoundMod(string? ModId, IReadOnlyList<string> Files);
public sealed class ModException(string message) : PlayerException(message);

/// <summary>
/// Copies a mod into the game folder and can take it out again. Every file it replaces is saved
/// first, and the record is written before touching the game, so an interrupted install can be undone.
/// </summary>
/// <param name="gameDir">Folder of the game's executable.</param>
/// <param name="store">Private folder for records and saved originals.</param>
/// <param name="gameIsOpen">Asked right before touching the game.</param>
public sealed class ModInstaller(string gameDir, string store, Func<bool>? gameIsOpen = null)
{
    private readonly string _game = Path.GetFullPath(gameDir);

    public IReadOnlyList<InstalledMod> Installed() => [.. Records("mod.json").OfType<InstalledMod>().OrderBy(m => m.Installed)];

    /// <summary>How many records cannot be read. Their mods are still in the game, but only the player can take them out.</summary>
    public int Damaged => Records("mod.json").Count(m => m is null);

    // Windows programs load these from their own folder if they find them there, which is how most mods get in. Games bring none.
    private static readonly string[] Doors = ["dinput8.dll", "dxgi.dll", "version.dll", "winmm.dll", "dsound.dll", "d3d11.dll", "d3d12.dll", "winhttp.dll", "wininet.dll"];

    /// <summary>
    /// Mods that the player put there without this app: the ones in <paramref name="known"/>, and one more entry with
    /// whatever else looks like a mod. They cannot be removed, because nobody knows what was there before.
    /// </summary>
    public IReadOnlyList<FoundMod> ByHand(IReadOnlyList<ModInfo> known)
    {
        if (!Directory.Exists(_game)) return [];
        var ours = Installed().SelectMany(m => m.Files).Select(f => f.Path).ToArray();
        bool Theirs(string relative) => !ours.Any(o => SamePath(o, relative)) && File.Exists(Path.Combine(_game, relative));

        var found = new List<FoundMod>();
        foreach (var mod in known)
        {
            var files = mod.Files.Select(f => Path.Combine(mod.Into ?? "", f)).ToArray();
            // Its own files tell which one it is. The door may be shared, or have another name.
            var own = files.Where(f => !Doors.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)).ToArray();
            if (own.Length > 0 && own.All(Theirs)) found.Add(new(mod.Id, [.. files.Where(Theirs)]));
        }

        var rest = Doors.Concat(Directory.EnumerateFiles(_game, "*.asi").Select(f => Path.GetFileName(f))).Where(Theirs)
            .Concat(UnrealMods().Where(Theirs))
            .Where(f => !found.Any(m => m.Files.Any(o => SamePath(o, f)))).ToArray();
        if (rest.Length > 0) found.Add(new(null, rest));
        return found;
    }

    // Unreal games load every .pak in a folder called ~mods, next to their own: <Project>/Binaries/Win64 and <Project>/Content/Paks.
    private IEnumerable<string> UnrealMods()
    {
        var paks = Path.GetFullPath(Path.Combine(_game, "..", "..", "Content", "Paks"));
        if (!Directory.Exists(paks)) return [];
        var all = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        return Directory.EnumerateDirectories(paks).Where(d => Path.GetFileName(d).ToLowerInvariant() is "~mods" or "logicmods" or "mods")
            .SelectMany(d => Directory.EnumerateFiles(d, "*.pak", all)).Select(f => Path.GetRelativePath(_game, f)).Order(StringComparer.OrdinalIgnoreCase);
    }

    private IEnumerable<InstalledMod?> Records(string file) =>
        !Directory.Exists(store) ? [] : Directory.GetDirectories(store).Select(d => Path.Combine(d, file)).Where(File.Exists).Select(Read);

    private static InstalledMod? Read(string record)
    {
        // The folder says which one it is, whatever the record claims.
        return SafeFile.Read<InstalledMod>(record) is { Files: not null, Name: not null } m ? m with { Id = Path.GetFileName(Path.GetDirectoryName(record))! } : null;
    }

    private void Write(InstalledMod mod, string file = "mod.json") => SafeFile.Write(Path.Combine(store, mod.Id, file), mod);

    private void NotWhilePlaying() { if (gameIsOpen?.Invoke() == true) throw new ModException("Cierra el juego primero."); }

    /// <param name="unpacked">Folder with the mod already extracted.</param>
    /// <param name="into">Subfolder of the game where it goes; empty for next to the executable.</param>
    /// <param name="rename">Files that change name: from the one in the download to the one in the game.</param>
    public InstalledMod Install(string name, string unpacked, string into = "", IReadOnlyDictionary<string, string>? rename = null, string? modId = null)
    {
        NotWhilePlaying();
        if (!Directory.Exists(_game)) throw new ModException("No encuentro la carpeta del juego.");
        var root = ContentRoot(unpacked);
        var all = Files(root).Select(f => (Source: f, Target: Plain(Path.Combine(into, Renamed(Path.GetRelativePath(root, f), rename))))).ToArray();
        var files = all.Where(f => !SafePath.IsProgram(f.Target)).ToArray();
        var skipped = all.Where(f => SafePath.IsProgram(f.Target)).Select(f => f.Target).ToArray();
        if (files.Length == 0)
            throw new ModException(skipped.Length > 0 ? "Este archivo es un instalador, no un mod. No ejecuto programas." : "El archivo no trae ningún fichero.");

        var others = Installed();
        foreach (var (_, target) in files)
        {
            if (others.FirstOrDefault(m => m.Files.Any(f => SamePath(f.Path, target))) is { } owner)
                throw new ModException($"Choca con «{owner.Name}»: los dos traen {target}. Quita ese primero.");
        }

        var id = $"{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}";
        var dir = Path.Combine(store, id);
        // A file that stayed behind when a mod was removed is not the game's, so it is not an original to go back to.
        var leftovers = Records("removed.json").OfType<InstalledMod>().SelectMany(m => m.Files).Where(f => !f.ReplacedOriginal).Select(f => f.Path).ToArray();
        var mod = new InstalledMod(id, name, DateTimeOffset.Now,
            [.. files.Select(f => new InstalledFile(f.Target, Hash(f.Source), File.Exists(Inside(f.Target)) && !leftovers.Any(l => SamePath(l, f.Target))))],
            modId, skipped, Complete: false);

        foreach (var f in mod.Files.Where(f => f.ReplacedOriginal)) Copy(Inside(f.Path), Path.Combine(dir, "original", f.Path));
        Write(mod);
        try
        {
            foreach (var (source, target) in files) Copy(source, Inside(target));
            mod = mod with { Complete = true };
            Write(mod);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Undo(mod, force: true);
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
        return Undo(mod, force: !mod.Complete);
    }

    private IReadOnlyList<string> Undo(InstalledMod mod, bool force)
    {
        var dir = Path.Combine(store, mod.Id);
        var kept = new List<InstalledFile>();
        foreach (var f in mod.Files)
        {
            var full = Inside(f.Path);
            var original = Path.Combine(dir, "original", f.Path);
            if (!force && File.Exists(full) && Hash(full) is var now && now != f.Sha256)
            {
                // It may be the original already, if removing it was interrupted.
                if (!f.ReplacedOriginal || now != Hash(original)) kept.Add(f);
                continue;
            }
            if (f.ReplacedOriginal) Copy(original, full);
            else if (File.Exists(full)) { File.Delete(full); DeleteEmptyParents(full); }
        }
        // Keep the saved originals if anything was skipped: they may still be needed.
        if (kept.Count == 0) Directory.Delete(dir, recursive: true);
        else
        {
            Write(mod with { Files = kept }, "removed.json");
            File.Delete(Path.Combine(dir, "mod.json"));
        }
        return [.. kept.Select(f => f.Path)];
    }

    // Archives often wrap everything in one folder named after the mod. Skip it, unless the game has that folder.
    private string ContentRoot(string dir)
    {
        while (Directory.GetFiles(dir).Length == 0 && Directory.GetDirectories(dir) is [var only]
               && !Directory.Exists(Path.Combine(_game, Path.GetFileName(only))))
            dir = only;
        return dir;
    }

    private static IEnumerable<string> Files(string root)
    {
        foreach (var e in new DirectoryInfo(root).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
        {
            // A link could point anywhere on the disk.
            if (e.LinkTarget is not null) throw new ModException($"El archivo trae un enlace ({e.Name}). No lo instalo.");
            if (e is FileInfo) yield return e.FullName;
        }
    }

    private string Inside(string relative) =>
        SafePath.Inside(_game, relative) ?? throw new ModException($"El mod intenta salir de la carpeta del juego ({relative}).");

    // The name that Windows will really use, so that "x.exe." or "a/./b" cannot pass for something else.
    private string Plain(string relative) =>
        relative.Contains(':') ? throw new ModException($"El mod trae un nombre no permitido ({relative}).") : Path.GetRelativePath(_game, Inside(relative)).TrimEnd('.', ' ');

    private static string Renamed(string path, IReadOnlyDictionary<string, string>? rename) =>
        rename?.FirstOrDefault(r => SamePath(r.Key, path)).Value ?? path;

    private static bool SamePath(string a, string b) =>
        string.Equals(a.Replace('\\', '/'), b.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to, overwrite: true);
    }

    private void DeleteEmptyParents(string file)
    {
        for (var d = Path.GetDirectoryName(file)!; d.Length > _game.Length && !Directory.EnumerateFileSystemEntries(d).Any(); d = Path.GetDirectoryName(d)!)
            Directory.Delete(d);
    }

    private static string Hash(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s));
    }
}
