using System.Security.Cryptography;
using System.Text.Json;

namespace OmniKami.Mods;

public sealed record InstalledFile(string Path, string Sha256, bool ReplacedOriginal);
/// <param name="ModId">Id in the game's mods.json, or null for a mod the player brought.</param>
/// <param name="Skipped">Programs that came with it and were not copied.</param>
/// <param name="Complete">False while copying. If it stays so, the machine died half way.</param>
public sealed record InstalledMod(
    string Id, string Name, DateTimeOffset Installed, IReadOnlyList<InstalledFile> Files, string? ModId = null, IReadOnlyList<string>? Skipped = null, bool Complete = true);
public sealed class ModException(string message) : Exception(message);

/// <summary>
/// Copies a mod into the game folder and can take it out again. Every file it replaces is saved
/// first, and the record is written before touching the game, so an interrupted install can be undone.
/// </summary>
/// <param name="gameDir">Folder of the game's executable.</param>
/// <param name="store">Private folder for records and saved originals.</param>
public sealed class ModInstaller(string gameDir, string store)
{
    // Mods are libraries and data. A program inside one is an installer or worse, and would run with the player's permissions.
    private static readonly string[] Programs = [".exe", ".bat", ".cmd", ".ps1", ".msi", ".scr", ".com", ".vbs", ".lnk", ".reg", ".sh", ".pif", ".hta", ".wsf", ".cpl", ".msc", ".url"];

    private readonly string _game = Path.GetFullPath(gameDir);

    public IReadOnlyList<InstalledMod> Installed() => [.. Records("mod.json").OfType<InstalledMod>().OrderBy(m => m.Installed)];

    /// <summary>How many records cannot be read. Their mods are still in the game, but only the player can take them out.</summary>
    public int Damaged => Records("mod.json").Count(m => m is null);

    private IEnumerable<InstalledMod?> Records(string file) =>
        !Directory.Exists(store) ? [] : Directory.GetDirectories(store).Select(d => Path.Combine(d, file)).Where(File.Exists).Select(Read);

    private static InstalledMod? Read(string record)
    {
        try
        {
            // The folder says which one it is, whatever the record claims.
            return JsonSerializer.Deserialize<InstalledMod>(File.ReadAllText(record)) is { Files: not null, Name: not null } m
                ? m with { Id = Path.GetFileName(Path.GetDirectoryName(record))! } : null;
        }
        catch (JsonException) { return null; }
    }

    private void Write(InstalledMod mod, string file = "mod.json")
    {
        var path = Path.Combine(store, mod.Id, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(mod));
        File.Move(path + ".new", path, overwrite: true);
    }

    /// <param name="unpacked">Folder with the mod already extracted.</param>
    /// <param name="into">Subfolder of the game where it goes; empty for next to the executable.</param>
    /// <param name="rename">Files that change name: from the one in the download to the one in the game.</param>
    public InstalledMod Install(string name, string unpacked, string into = "", IReadOnlyDictionary<string, string>? rename = null, string? modId = null)
    {
        if (!Directory.Exists(_game)) throw new ModException("No encuentro la carpeta del juego.");
        var root = ContentRoot(unpacked);
        var all = Files(root).Select(f => (Source: f, Target: Plain(Path.Combine(into, Renamed(Path.GetRelativePath(root, f), rename))))).ToArray();
        var files = all.Where(f => !IsProgram(f.Target)).ToArray();
        var skipped = all.Where(f => IsProgram(f.Target)).Select(f => f.Target).ToArray();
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
    public IReadOnlyList<string> Uninstall(string id) =>
        Installed().FirstOrDefault(m => m.Id == id) is { } mod
            // One that was never finished has files cut in half, which look as if somebody had changed them.
            ? Undo(mod, force: !mod.Complete) : throw new ModException("Ese mod ya no está.");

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

    private string Inside(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(_game, relative));
        return full.StartsWith(_game + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? full : throw new ModException($"El mod intenta salir de la carpeta del juego ({relative}).");
    }

    // The name that Windows will really use, so that "x.exe." or "a/./b" cannot pass for something else.
    private string Plain(string relative) =>
        relative.Contains(':') ? throw new ModException($"El mod trae un nombre no permitido ({relative}).") : Path.GetRelativePath(_game, Inside(relative)).TrimEnd('.', ' ');

    private static bool IsProgram(string path) => Programs.Contains(Path.GetExtension(path).ToLowerInvariant());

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
