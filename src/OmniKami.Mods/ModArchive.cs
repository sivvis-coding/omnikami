using System.Collections.Concurrent;
using OmniKami.Games;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace OmniKami.Mods;

/// <summary>A mod as it is downloaded: zip, 7z or rar. Nothing in it is trusted.</summary>
public static class ModArchive
{
    public static readonly string[] Extensions = [".zip", ".7z", ".rar"];
    private const long MaxBytes = 4L << 30; // more than any graphics mod, less than what would fill the disk
    private const int MaxFiles = 20_000;

    public static bool IsArchive(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Names of the files inside, with forward slashes.</summary>
    public static IReadOnlyList<string> List(string archive) => Guard(archive, a =>
        Few(a).Where(e => e.Key is not null).Select(e => Clean(e.Key!)).ToArray());

    private const string TooBig = "El archivo es demasiado grande para ser un mod.";

    // Stops counting as soon as there are too many: an archive can claim to have millions.
    private static IArchiveEntry[] Few(IArchive a)
    {
        var some = a.Entries.Take(MaxFiles + 1).ToArray();
        return some.Length > MaxFiles ? throw new ModException(TooBig) : [.. some.Where(e => !e.IsDirectory)];
    }

    /// <summary>Unpacks into an empty folder. Refuses links, encrypted files and anything that would land outside.</summary>
    public static void Extract(string archive, string into) => Guard(archive, a =>
    {
        var root = Path.GetFullPath(into);
        Directory.CreateDirectory(root);
        var entries = Few(a);
        long size = 0;
        foreach (var e in entries)
            if (e.Size > MaxBytes || (size += Math.Max(0, e.Size)) > MaxBytes) throw new ModException(TooBig);
        if (entries.Length == 0) throw new ModException("El archivo está vacío.");
        if (entries.Any(e => e.IsEncrypted)) throw new ModException("El archivo tiene contraseña. Descomprímelo tú y vuelve a comprimirlo sin ella.");
        if (new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace < size + (200L << 20)) throw new ModException("No hay espacio suficiente en el disco.");

        long left = MaxBytes; // sizes declared in the archive may lie
        foreach (var (entry, open) in Files(a))
        {
            var name = Clean(entry.Key ?? "");
            if (!string.IsNullOrEmpty(entry.LinkTarget)) throw new ModException($"El archivo trae un enlace ({name}). No lo instalo.");
            if (SafePath.Inside(root, name) is not { } target)
                throw new ModException($"El archivo intenta escribir fuera de su carpeta ({name}). No lo instalo.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var from = open();
            using var to = File.Create(target);
            left = Copy(from, to, left);
        }
        return 0;
    });

    // Solid archives, and every 7z, have to be read from start to end; the others, file by file.
    private static IEnumerable<(IEntry Entry, Func<Stream> Open)> Files(IArchive a)
    {
        if (!a.IsSolid && a.Type != ArchiveType.SevenZip)
        {
            foreach (var e in a.Entries.Where(e => !e.IsDirectory)) yield return (e, e.OpenEntryStream);
            yield break;
        }
        using var reader = a.ExtractAllEntries();
        while (reader.MoveToNextEntry())
            if (!reader.Entry.IsDirectory) yield return (reader.Entry, reader.OpenEntryStream);
    }

    private static long Copy(Stream from, Stream to, long left)
    {
        var buffer = new byte[1 << 16];
        for (int n; (n = from.Read(buffer)) > 0;)
        {
            if ((left -= n) < 0) throw new ModException("El archivo ocupa mucho más de lo que dice. No lo instalo.");
            to.Write(buffer, 0, n);
        }
        return left;
    }

    // Empty and "." steps mean nothing, and Windows changes some names ("a.exe::$DATA" is "a.exe"): what is checked must be what ends up on the disk.
    private static string Clean(string key)
    {
        var steps = key.Replace('\\', '/').Split('/').Where(s => s is not ("" or ".")).ToArray();
        return steps.All(s => s == ".." || (SafePath.IsOrdinary(s) && !s.Contains(':'))) ? string.Join('/', steps) : throw new ModException($"El archivo trae un nombre no permitido ({key}). No lo instalo.");
    }

    private static T Guard<T>(string archive, Func<IArchive, T> use)
    {
        try
        {
            using var a = ArchiveFactory.OpenArchive(archive);
            return use(a);
        }
        // A damaged file can make the library fail in any way, not only in the ones it documents.
        catch (Exception e) when (e is EndOfStreamException or not (ModException or IOException or UnauthorizedAccessException))
        {
            throw new ModException($"No puedo abrir {Path.GetFileName(archive)}: está dañado o a medio descargar.");
        }
    }
}

/// <summary>Finds the download of a recommended mod, so that nobody has to look for it with a gamepad.</summary>
public static class DownloadFinder
{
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
        foreach (var path in Archives(downloads).Take(30))
        {
            if (Contents(path) is not { } files) continue;
            for (int i = 0; i < mods.Count; i++)
                if (found[i] is null && Matches(files, mods[i])) found[i] = path;
        }
        return found;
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

    /// <summary>True if it has every main file, under the name it has in the download.</summary>
    public static bool Matches(IReadOnlyList<string> files, ModInfo mod)
    {
        var names = files.Select(f => Path.GetFileName(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return mod.Files.All(f => names.Contains(Path.GetFileName(
            mod.Rename?.FirstOrDefault(r => r.Value.Equals(f, StringComparison.OrdinalIgnoreCase)).Key ?? f)));
    }
}

/// <param name="Text">What to tell the player; empty when it is known that there is none.</param>
public sealed record AntiCheatVerdict(bool Blocked, string Text);

/// <summary>Looks for the anti-cheat programs that ban players over modified files.</summary>
public static class AntiCheatScan
{
    /// <summary>What the game folder in <paramref name="installDir"/> has, together with what is known of the game.</summary>
    public static AntiCheatVerdict Check(GameProfile game, string? installDir)
    {
        var found = Find(installDir);
        if (game.AntiCheat == AntiCheat.Present || found is not null) return new(true, $"Este juego lleva {found ?? "antitrampas"}. No instalo mods: te podrían expulsar.");
        return new(false, game.AntiCheat == AntiCheat.Unknown ? "No está confirmado si este juego lleva antitrampas. Si juegas en línea, quita antes los mods." : "");
    }

    private static readonly (string Pattern, string Name)[] Known =
    [
        ("EasyAntiCheat*", "Easy Anti-Cheat"), ("start_protected_game.exe", "Easy Anti-Cheat"), ("BattlEye*", "BattlEye"), ("*_BE.exe", "BattlEye"),
        ("EAAntiCheat*", "EA AntiCheat"), ("ACE-*", "Anti-Cheat Expert"), ("GameGuard*", "nProtect GameGuard"), ("equ8*", "EQU8"),
    ];

    /// <param name="installDir">Top folder of the game, not only the one with the executable.</param>
    /// <returns>Its name, or null if none was found. Not finding one does not prove that there is none.</returns>
    public static string? Find(string? installDir)
    {
        if (!Directory.Exists(installDir)) return null;
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (var path in Directory.EnumerateFileSystemEntries(installDir, "*", options))
            foreach (var (pattern, name) in Known)
                if (System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, Path.GetFileName(path.AsSpan()))) return name;
        return null;
    }
}
