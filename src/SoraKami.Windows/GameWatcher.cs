using System.Diagnostics;
using System.Runtime.InteropServices;
using SoraKami.Games;

namespace SoraKami.Windows;

/// <param name="Folder">Where the game is installed, when known.</param>
public sealed record KnownGame(GameProfile Profile, string? Folder = null, string? Build = null)
{
    /// <summary>The ones with a folder in games/, and everything else that Steam has installed.</summary>
    public static IEnumerable<KnownGame> From(IReadOnlyList<GameProfile> profiles, IReadOnlyList<InstalledGame> steam) =>
        profiles.Select(g => (Game: g, Steam: steam.FirstOrDefault(s => s.AppId == g.SteamAppId)))
            .Select(g => new KnownGame(g.Game, g.Steam?.Folder, g.Steam?.Build))
            .Concat(steam.Where(s => profiles.All(g => g.SteamAppId != s.AppId))
                .Select(s => new KnownGame(GameProfile.Generic(s.Name, "", s.AppId), s.Folder, s.Build)));
}
public sealed record Program(int Id, string Path, long Memory, bool HasWindow, bool InFront);
public sealed record RunningGame(KnownGame Game, int ProcessId, string ExePath);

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
        Find(games, [.. programs.Select(p => (p, Slashes(p.Path), FileName(p.Path)))]); // once per program, not once per game too

    private static RunningGame? Find(IReadOnlyList<KnownGame> games, (Program Program, string Path, string Name)[] running) =>
        (from game in games
         let folder = game.Folder is { } f ? Slashes(f).TrimEnd('/') + "/" : null
         from r in running
         where game.Profile.Exe.Length > 0
             ? game.Profile.Exes.Contains(r.Name, StringComparer.OrdinalIgnoreCase)
             : folder is not null && r.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && !NotTheGame.Any(n => r.Name.Contains(n, StringComparison.OrdinalIgnoreCase))
         orderby r.Program.InFront descending, r.Program.HasWindow descending, r.Program.Memory descending
         select new RunningGame(game, r.Program.Id, r.Program.Path)).FirstOrDefault();

    /// <summary>The last part of a Windows path, also when the tests run on Linux.</summary>
    public static string FileName(string path) => System.IO.Path.GetFileName(Slashes(path));
    private static string Slashes(string path) => path.Replace('\\', '/');

    /// <summary>Asks it to close, as the X of its window does. It is never forced to: it may be saving, or want to ask something.</summary>
    /// <returns>False if it cannot even be asked.</returns>
    public static bool Close(int process)
    {
        try { using var p = Process.GetProcessById(process); return p.CloseMainWindow(); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>Everything running that has a path we may read. System programs are left out by Windows itself.</summary>
    public static IReadOnlyList<Program> Programs()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
        var found = new List<Program>();
        var windows = WithWindow();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try { if (PathOf(p.Id) is { } path) found.Add(new(p.Id, path, p.WorkingSet64, windows.Contains(p.Id), p.Id == front)); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // closed meanwhile
            }
        }
        return found;
    }

    // Process.MainWindowHandle goes through every window again for each process. Once is enough.
    private static HashSet<int> WithWindow()
    {
        _seen = [];
        EnumWindows(&See, 0);
        return _seen;
    }

    [ThreadStatic] private static HashSet<int>? _seen;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int See(nint window, nint _)
    {
        const uint Owner = 4;
        if (IsWindowVisible(window) && GetWindow(window, Owner) == 0)
        {
            GetWindowThreadProcessId(window, out uint process);
            _seen!.Add((int)process);
        }
        return 1; // go on
    }

    /// <summary>Cheap check for while a game is open: whether it still is, and what is in front.</summary>
    public static (bool Open, Program? Front) Look(int process)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
        return (PathOf(process) is not null, PathOf((int)front) is { } path ? new((int)front, path, 0, true, true) : null);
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

    [LibraryImport("user32.dll")] private static partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint parameter);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindowVisible(nint window);
    [LibraryImport("user32.dll")] private static partial nint GetWindow(nint window, uint relation);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("kernel32.dll")] private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);
    [LibraryImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint h);
    [LibraryImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool QueryFullProcessImageNameW(nint h, uint flags, char* name, ref uint size);
}
