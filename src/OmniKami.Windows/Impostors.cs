using System.Runtime.InteropServices;

namespace OmniKami.Windows;

/// <summary>
/// Most mods get into a game by leaving a library named like one of Windows next to it. If one is unpacked where this program
/// is, which is often the downloads folder, it would get in here too, through what draws the windows.
/// </summary>
public static partial class Impostors
{
    /// <returns>The names of those next to <paramref name="program"/>.</returns>
    public static IReadOnlyList<string> Beside(string program, string windows) =>
        [.. Directory.EnumerateFiles(Path.GetDirectoryName(program)!, "*.dll").Select(f => Path.GetFileName(f)).Where(f => File.Exists(Path.Combine(windows, f))).Order()];

    /// <summary>Tells the player before there is any window, and waits.</summary>
    public static void Warn(IReadOnlyList<string> impostors)
    {
        const uint warning = 0x30, inFront = 0x10000;
        _ = MessageBoxW(0, $"Al lado de OmniKami hay ficheros que se llaman como otros de Windows: {string.Join(", ", impostors)}.\n\n"
            + "Suelen venir dentro de un mod, y se me colarían a mí en vez de al juego. Pon OmniKami.exe en una carpeta para él solo y ábrelo desde allí.", "OmniKami", warning | inFront);
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int MessageBoxW(nint window, string text, string title, uint kind);
}
