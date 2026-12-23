using System.Security.Cryptography;
using System.Text.Json;

namespace OmniKami.Mods;

public sealed record InstalledFile(string Path, string Sha256, bool ReplacedOriginal);
/// <param name="ModId">Id in the game's mods.json, or null for a mod the player brought.</param>
/// <param name="Skipped">Programs that came with it and were not copied.</param>
public sealed record InstalledMod(
    string Id, string Name, DateTimeOffset Installed, IReadOnlyList<InstalledFile> Files, string? ModId = null, IReadOnlyList<string>? Skipped = null);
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
    private static readonly string[] Programs = [".exe", ".bat", ".cmd", ".ps1", ".msi", ".scr", ".com", ".vbs", ".lnk", ".reg", ".sh"];

    private readonly string _game = Path.GetFullPath(gameDir);

    public IReadOnlyList<InstalledMod> Installed() =>
        !Directory.Exists(store) ? [] :
        [.. Directory.EnumerateFiles(store, "mod.json", SearchOption.AllDirectories)
            .Select(f => JsonSerializer.Deserialize<InstalledMod>(File.ReadAllText(f))!)
            .OrderBy(m => m.Installed)];

    /// <param name="unpacked">Folder with the mod already extracted.</param>
    /// <param name="into">Subfolder of the game where it goes; empty for next to the executable.</param>
    /// <param name="rename">Files that change name: from the one in the download to the one in the game.</param>
    public InstalledMod Install(string name, string unpacked, string into = "", IReadOnlyDictionary<string, string>? rename = null, string? modId = null)
    {
        if (!Directory.Exists(_game)) throw new ModException("No encuentro la carpeta del juego.");
        var root = ContentRoot(unpacked);
        var all = Files(root).Select(f => (Source: f, Target: Path.Combine(into, Renamed(Path.GetRelativePath(root, f), rename)))).ToArray();
        var files = all.Where(f => !IsProgram(f.Target)).ToArray();
        var skipped = all.Where(f => IsProgram(f.Target)).Select(f => f.Target).ToArray();
        if (files.Length == 0)
            throw new ModException(skipped.Length > 0 ? "Este archivo es un instalador, no un mod. No ejecuto programas." : "El archivo no trae ningún fichero.");

        var others = Installed();
        foreach (var (_, target) in files)
        {
            Inside(target);
            if (others.FirstOrDefault(m => m.Files.Any(f => SamePath(f.Path, target))) is { } owner)
                throw new ModException($"Choca con «{owner.Name}»: los dos traen {target}. Quita ese primero.");
        }

        var id = $"{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}";
        var dir = Path.Combine(store, id);
        var mod = new InstalledMod(id, name, DateTimeOffset.Now,
            [.. files.Select(f => new InstalledFile(f.Target, Hash(f.Source), File.Exists(Inside(f.Target))))], modId, skipped);

        foreach (var f in mod.Files.Where(f => f.ReplacedOriginal)) Copy(Inside(f.Path), Path.Combine(dir, "original", f.Path));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "mod.json"), JsonSerializer.Serialize(mod));
        try
        {
            foreach (var (source, target) in files) Copy(source, Inside(target));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Undo(mod, force: true);
            throw new ModException($"No he podido copiar el mod y lo he dejado todo como estaba: {e.Message}");
        }
        return mod;
    }

    /// <summary>Returns files left in place because something else, such as a game update, changed them.</summary>
    public IReadOnlyList<string> Uninstall(string id) =>
        Undo(Installed().FirstOrDefault(m => m.Id == id) ?? throw new ModException("Ese mod ya no está."), force: false);

    private List<string> Undo(InstalledMod mod, bool force)
    {
        var dir = Path.Combine(store, mod.Id);
        var kept = new List<string>();
        foreach (var f in mod.Files)
        {
            var full = Inside(f.Path);
            if (!force && File.Exists(full) && Hash(full) != f.Sha256) { kept.Add(f.Path); continue; }
            if (f.ReplacedOriginal) Copy(Path.Combine(dir, "original", f.Path), full);
            else if (File.Exists(full)) { File.Delete(full); DeleteEmptyParents(full); }
        }
        // Keep the saved originals if anything was skipped: they may still be needed.
        if (kept.Count == 0) Directory.Delete(dir, recursive: true);
        else File.Move(Path.Combine(dir, "mod.json"), Path.Combine(dir, "removed.json"), overwrite: true);
        return kept;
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
