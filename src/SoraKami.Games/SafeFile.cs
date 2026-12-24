using System.Text.Json;

namespace SoraKami.Games;

/// <summary>
/// Files that must survive a dead battery: written aside and then swapped, so there is always a
/// whole one. What makes changes undoable is kept this way.
/// </summary>
public static class SafeFile
{
    /// <summary>Name of a file while it is being written. The program was called OmniKami: what it left half done has to be recognised by this one.</summary>
    public static string Draft(string path) => path + HalfWritten;
    private const string HalfWritten = ".omnikami";
    public static bool IsDraft(string path) => path.EndsWith(HalfWritten, StringComparison.OrdinalIgnoreCase);

    public static void Write(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var file = File.Create(Draft(path)))
        {
            file.Write(content);
            file.Flush(flushToDisk: true); // or the name could reach the disk before the content
        }
        Swap(path);
    }

    /// <summary>Also when there is one already. That one is not written over: it may be another name of a file of somebody else, which is how Vortex puts its mods.</summary>
    public static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        var draft = Draft(to);
        try
        {
            Remove(draft);
            File.Copy(from, draft);
            // What is read-only cannot be flushed or replaced.
            var attributes = File.GetAttributes(draft);
            File.SetAttributes(draft, FileAttributes.Normal);
            using (var file = File.OpenHandle(draft, FileMode.Open, FileAccess.Write)) RandomAccess.FlushToDisk(file);
            if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
            Swap(to);
            File.SetAttributes(to, attributes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Remove(draft); throw; } // half of it is of no use
    }

    /// <summary>Deletes a file, if there is one, even if it is read-only.</summary>
    public static void Remove(string path)
    {
        if (!File.Exists(path)) return;
        File.SetAttributes(path, FileAttributes.Normal);
        File.Delete(path);
    }

    private static void Swap(string path) => Move(Draft(path), path);

    /// <summary>Takes the place of the one that is there.</summary>
    public static void Move(string from, string to)
    {
        for (int left = 50; ; left--)
        {
            try { File.Move(from, to, overwrite: true); return; }
            // An antivirus is looking at it. It takes a moment, and longer while a game keeps the machine busy.
            catch (Exception e) when (left > 0 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(20); }
        }
    }

    public static void Write<T>(string path, T value) => Write(path, JsonSerializer.SerializeToUtf8Bytes(value));

    /// <summary>Null if there is no file or it is damaged.</summary>
    public static T? Read<T>(string path) where T : class
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(path)) : null; }
        catch (JsonException) { return null; }
    }
}
