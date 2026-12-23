using System.Diagnostics;
using System.Runtime.InteropServices;
using OmniKami.Games;

namespace OmniKami.Windows;

/// <param name="Folder">Where the game is installed, when known.</param>
public sealed record KnownGame(GameProfile Profile, string? Folder = null, string? Build = null);
public sealed record Program(int Id, string Path, long Memory, bool HasWindow, bool InFront);
public sealed record RunningGame(KnownGame Game, int ProcessId, string ExePath, bool InFront);

/// <summary>Notices which game is open and whether the player is looking at it.</summary>
public static unsafe partial class GameWatcher
{
    private static readonly string[] NotTheGame = ["crash", "launcher", "unins", "setup", "report", "redist", "easyanticheat", "beservice", "webhelper", "overlay"];

    public static RunningGame? Find(IReadOnlyList<KnownGame> games) => Find(games, Programs());

    /// <summary>
    /// With a folder in games/ the program is known. For any other game it is the one running from its
    /// install folder: the one in front, or the one using most memory, which rules out helpers.
    /// </summary>
    public static RunningGame? Find(IReadOnlyList<KnownGame> games, IReadOnlyList<Program> programs) =>
        (from game in games
         from p in programs
         let name = System.IO.Path.GetFileName(p.Path.Replace('\\', '/'))
         where game.Profile.Exe.Length > 0
             ? game.Profile.Exes.Contains(name, StringComparer.OrdinalIgnoreCase)
             : game.Folder is { } folder && Under(p.Path, folder) && !NotTheGame.Any(n => name.Contains(n, StringComparison.OrdinalIgnoreCase))
         orderby p.InFront descending, p.HasWindow descending, p.Memory descending
         select new RunningGame(game, p.Id, p.Path, p.InFront)).FirstOrDefault();

    private static bool Under(string path, string folder) =>
        path.Replace('\\', '/').StartsWith(folder.Replace('\\', '/').TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Everything running that has a path we may read. System programs are left out by Windows itself.</summary>
    public static IReadOnlyList<Program> Programs()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
        var found = new List<Program>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try { if (PathOf(p.Id) is { } path) found.Add(new(p.Id, path, p.WorkingSet64, p.MainWindowHandle != 0, p.Id == front)); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // closed meanwhile
            }
        }
        return found;
    }

    /// <summary>Cheap check for while a game is open: whether it still is, and whether it is in front.</summary>
    public static (bool Open, bool InFront) Look(int process)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
        return (PathOf(process) is not null, front == process);
    }

    // Unlike Process.MainModule, this works for games started as administrator or guarded by anti-cheat.
    private static string? PathOf(int id)
    {
        const uint QueryLimited = 0x1000;
        nint h = OpenProcess(QueryLimited, false, (uint)id);
        if (h == 0) return null;
        try
        {
            var buffer = stackalloc char[1024];
            uint size = 1024;
            return QueryFullProcessImageNameW(h, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
        }
        finally { CloseHandle(h); }
    }

    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("kernel32.dll")] private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);
    [LibraryImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint h);
    [LibraryImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool QueryFullProcessImageNameW(nint h, uint flags, char* name, ref uint size);
}
