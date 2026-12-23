using System.Text.Json;

namespace OmniKami.Games;

/// <summary>
/// Files that must survive a dead battery: written aside and then swapped, so there is always a
/// whole one. What makes changes undoable is kept this way.
/// </summary>
public static class SafeFile
{
    public static void Write(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var draft = path + ".omnikami";
        using (var file = File.Create(draft))
        {
            file.Write(content);
            file.Flush(flushToDisk: true); // or the name could reach the disk before the content
        }
        for (int left = 50; ; left--)
        {
            try { File.Move(draft, path, overwrite: true); return; }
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
