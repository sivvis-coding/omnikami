using SoraKami.Games;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace SoraKami.Mods;

/// <summary>A mod as it is downloaded: zip, 7z or rar. Nothing in it is trusted.</summary>
public static class ModArchive
{
    public static readonly string[] Extensions = [".zip", ".7z", ".rar"];
    internal const long MaxBytes = 4L << 30; // more than any graphics mod, less than what would fill the disk
    private const int MaxFiles = 20_000;
    private const int LongestName = 260; // what most programs can open, with the folder of the game and all
    private const int MostFolders = 50; // one inside another. That long there can be 129, and going through all of them takes more than a gigabyte

    public static bool IsArchive(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Names of the files inside that are for the game, with forward slashes.</summary>
    public static IReadOnlyList<string> List(string archive) => Guard(archive, a =>
        Few(a).Where(e => e.Key is not null).Select(e => Clean(e.Key!)).Where(n => !IsNote(n)).ToArray());

    /// <summary>
    /// For whoever installs it, or for another manager of mods. Two mods may well have one with the same name, and one that is beside
    /// the folder of the mod would hide that it is only what it comes wrapped in.
    /// </summary>
    private static bool IsNote(string name)
    {
        var file = Path.GetFileNameWithoutExtension(name);
        bool Has(params string[] words) => words.Any(w => file.Contains(w, StringComparison.OrdinalIgnoreCase));
        bool Starts(params string[] words) => words.Any(w => file.StartsWith(w, StringComparison.OrdinalIgnoreCase));
        // What Vortex leaves in a game would speak here for the mods that are already there.
        return VortexLists.IsOwn(name) || Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".md" or ".pdf" or ".rtf" or ".doc" or ".docx" or ".nfo" or ".url" => true,
            ".txt" or "" => Has("readme", "read me", "read_me", "leeme", "léeme", "license", "licence") || Starts("copying", "changelog", "change log", "credits", "install", "instruc", "how to", "extract"),
            ".html" => Has("readme"),
            ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" => Starts("preview", "screenshot", "thumbnail"),
            ".ini" => file.Equals("modinfo", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private const string TooBig = "El archivo es demasiado grande para ser un mod.";

    // Stops counting as soon as there are too many: an archive can claim to have millions. And no disk could have a file that is also a folder.
    private static IArchiveEntry[] Few(IArchive a)
    {
        var some = a.Entries.Take(MaxFiles + 1).ToArray();
        if (some.Length > MaxFiles) throw new ModException(TooBig);
        IArchiveEntry[] files = [.. some.Where(e => !e.IsDirectory)];
        string[] names = [.. files.Select(e => Clean(e.Key ?? ""))];
        var all = names.ToHashSet(StringComparer.OrdinalIgnoreCase); // and not the folders, which can be a million
        return names.SelectMany(n => Folders.Steps(Folders.Of(n)).Skip(1)).FirstOrDefault(all.Contains) is { } both ? throw new ModException($"El archivo trae «{both}» como fichero y como carpeta a la vez. No lo instalo.") : files;
    }

    /// <summary>Unpacks into an empty folder what is for the game. Refuses links, encrypted files and anything that would land outside.</summary>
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
            if (IsNote(name)) continue;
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

    // Empty and "." steps mean nothing, ".." takes back the one before, and Windows changes some names ("a.exe::$DATA" is "a.exe"): what is checked must be what ends up on the disk.
    private static string Clean(string key)
    {
        if (key.Length > LongestName || key.Count(c => c is '/' or '\\') > MostFolders) throw new ModException($"El archivo trae un nombre demasiado largo ({SafePath.Shown(key, 40)}). No lo instalo.");
        var steps = new List<string>();
        foreach (var s in key.Replace('\\', '/').Split('/').Where(s => s is not ("" or ".")))
        {
            if (s == ".." && steps.Count > 0 && steps[^1] != "..") steps.RemoveAt(steps.Count - 1);
            else if (s == ".." || SafePath.IsOrdinary(s) && !s.Contains(':')) steps.Add(s);
            else throw new ModException($"El archivo trae un nombre no permitido ({SafePath.Shown(key, 100)}). No lo instalo.");
        }
        return string.Join('/', steps);
    }

    // The more it is compressed, the more memory it takes to open. This is as much as leaves room for the rest of what the application may use.
    static ModArchive() => DictionarySizeLimits.Rar5 = DictionarySizeLimits.Lzma = DictionarySizeLimits.Lzma2 = 256L << 20;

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
            throw new ModException($"No puedo abrir {Path.GetFileName(archive)}: está dañado o a medio descargar, o pide demasiada memoria. Prueba a descomprimirlo tú y a comprimirlo otra vez en .zip.");
        }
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
