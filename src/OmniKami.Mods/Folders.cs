using System.IO.Enumeration;

namespace OmniKami.Mods;

/// <summary>Looks at the folders of a game without going through links, which may lead to the files of another game or to anything.</summary>
internal static class Folders
{
    /// <summary>Every file below. The folder itself can be a link: it is the one that was asked for.</summary>
    public static IEnumerable<string> Below(string folder) => !Directory.Exists(folder) ? [] :
        new FileSystemEnumerable<string>(folder, (ref FileSystemEntry e) => e.ToFullPath(), new() { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true })
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory,
            ShouldRecursePredicate = (ref FileSystemEntry e) => !e.Attributes.HasFlag(FileAttributes.ReparsePoint),
        };

    /// <exception cref="ModException">There is a link between the top folder and the file.</exception>
    public static void NotThroughLinks(string file, string top)
    {
        foreach (var d in Between(file, top))
            if (Directory.Exists(d) && File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint))
                throw new ModException($"«{Path.GetFileName(d)}» es un enlace a otra carpeta, y no toco lo que hay ahí.");
    }

    public static void DeleteEmptyParents(string file, string top)
    {
        foreach (var d in Between(file, top).Where(Directory.Exists))
        {
            if (Directory.EnumerateFileSystemEntries(d).Any()) return;
            try { Directory.Delete(d); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // somebody is in it, and it does no harm
        }
    }

    /// <summary>From the one of the file up, without the top one.</summary>
    private static IEnumerable<string> Between(string file, string top)
    {
        for (var d = Path.GetDirectoryName(file)!; d.Length > top.Length; d = Path.GetDirectoryName(d)!) yield return d;
    }
}
