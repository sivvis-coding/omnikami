using System.Reflection;
using System.Text.Json;
using OmniKami.Games;
using OmniKami.Mods;
using OmniKami.Performance;
using OmniKami.Performance.Settings;
using OmniKami.Trophies;
using OmniKami.Windows;

namespace OmniKami.App;

/// <summary>What is remembered about a game between sessions.</summary>
/// <param name="ExePath">Where its program was seen running.</param>
/// <param name="AddedName">Set for games the player added by hand.</param>
public sealed record SavedGame(GamePlan Plan, string? ExePath = null, string? AddedName = null);

/// <summary>
/// Joins the modules: knows the games, notices when one opens or closes and runs its session.
/// <see cref="Tick"/> does the watching and must be called every couple of seconds.
/// </summary>
public sealed class GameHub : IDisposable
{
    private readonly IEnumerable<GameFolder> _builtIn;
    private readonly string _savedPath;
    private readonly Dictionary<string, SavedGame> _saved;
    private readonly Lock _lock = new();
    private IDisposable? _measuring;
    private int _process;

    public IHandheld Handheld { get; }
    public SessionLog Log { get; }
    public IReadOnlyList<KnownGame> Games { get; private set; } = [];
    public IReadOnlyList<GameError> Errors { get; private set; } = [];

    /// <summary>The game that is open now.</summary>
    public KnownGame? Active { get; private set; }
    public GameSession? Session { get; private set; }

    /// <summary>A game was opened or closed. Raised from any thread.</summary>
    public event Action? ActiveChanged;
    /// <summary>New measurements, or something to tell the player. Raised from any thread.</summary>
    public event Action<LiveState>? Live;
    public event Action<string>? Message;

    public GameHub(IHandheld handheld, IEnumerable<GameFolder>? builtIn = null)
    {
        Handheld = handheld;
        _builtIn = builtIn ?? BuiltInGames();
        Log = new(Path.Combine(handheld.DataFolder, "sessions.jsonl"));
        _savedPath = Path.Combine(handheld.DataFolder, "games.json");
        _saved = ReadSaved();
        // If the last time ended badly, the driver is still as that game wanted it.
        TryRestoreDriver();
        Reload();
    }

    public static IEnumerable<GameFolder> BuiltInGames()
    {
        var assembly = Assembly.GetExecutingAssembly();
        return assembly.GetManifestResourceNames().Where(n => n.StartsWith("games/")).Select(n => n.Split('/')[1]).Distinct().Order()
            .Select(id => new GameFolder(id, file =>
            {
                using var s = assembly.GetManifestResourceStream($"games/{id}/{file}");
                if (s is null) return null;
                using var r = new StreamReader(s);
                return r.ReadToEnd();
            })).ToArray();
    }

    /// <summary>Looks again for installed games and for game folders the player is trying.</summary>
    public void Reload()
    {
        var catalog = GameCatalog.Load(_builtIn, GameFolder.InDirectory(Path.Combine(Handheld.DataFolder, "games")));
        var steam = Handheld.SteamGames();
        var tailored = catalog.Games.Select(g => (Game: g, Steam: steam.FirstOrDefault(s => s.AppId == g.SteamAppId)))
            .Select(g => new KnownGame(g.Game, g.Steam?.Folder, g.Steam?.Build));
        var others = steam.Where(s => catalog.Games.All(g => g.SteamAppId != s.AppId))
            .Select(s => new KnownGame(GameProfile.Generic(s.Name, "", s.AppId), s.Folder, s.Build));
        var added = _saved.Where(s => s.Value is { AddedName: not null, ExePath: not null })
            .Select(s => new KnownGame(GameProfile.Generic(s.Value.AddedName!, Path.GetFileName(s.Value.ExePath!.Replace('\\', '/')), null), Folder(s.Value.ExePath!)));
        (Games, Errors) = ([.. tailored, .. others, .. added], catalog.Errors);
    }

    /// <summary>Adds a program that is running as a game.</summary>
    public KnownGame Add(Program program)
    {
        var name = Path.GetFileNameWithoutExtension(program.Path.Replace('\\', '/'));
        var id = GameProfile.Generic(name, program.Path.Replace('\\', '/'), null).Id;
        Save(id, new(Saved(id).Plan, program.Path, name));
        Reload();
        return Games.First(g => g.Profile.Id == id);
    }

    public SavedGame Saved(string id) { lock (_lock) return _saved.GetValueOrDefault(id) ?? new(new()); }

    private void Save(string id, SavedGame game)
    {
        lock (_lock)
        {
            _saved[id] = game;
            Directory.CreateDirectory(Handheld.DataFolder);
            File.WriteAllText(_savedPath + ".new", JsonSerializer.Serialize(_saved));
            File.Move(_savedPath + ".new", _savedPath, overwrite: true);
        }
    }

    /// <summary>Remembers the plan, and applies it at once if the game is open.</summary>
    public void SetPlan(KnownGame game, GamePlan plan)
    {
        Save(game.Profile.Id, Saved(game.Profile.Id) with { Plan = plan });
        if (Active?.Profile.Id == game.Profile.Id) Session?.SetPlan(plan);
    }

    // --- what each game has at hand ---

    /// <summary>Folder of the game's program, or null if it has never been seen and cannot be found.</summary>
    public string? ProgramFolder(KnownGame game)
    {
        if (Saved(game.Profile.Id).ExePath is { } seen && File.Exists(seen)) return Folder(seen);
        if (game.Folder is not { } root || game.Profile.Exe.Length == 0 || !Directory.Exists(root)) return null;
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        return game.Profile.Exes.SelectMany(exe => Directory.EnumerateFiles(root, exe, options)).FirstOrDefault() is { } found ? Folder(found) : null;
    }

    public ModInstaller? ModsOf(KnownGame game) =>
        ProgramFolder(game) is { } folder ? new(folder, Path.Combine(Handheld.DataFolder, "mods", game.Profile.Id)) : null;

    /// <summary>Null when the game folder does not say where its options are.</summary>
    public GameSettings? SettingsOf(KnownGame game)
    {
        if (game.Profile.Settings is not { } s) return null;
        var paths = game.Profile.SettingsPaths(Path.GetFileName(Saved(game.Profile.Id).ExePath?.Replace('\\', '/')))
            .Select(p => Handheld.Resolve(p, ProgramFolder(game))).OfType<string>().ToArray();
        var path = paths.FirstOrDefault(File.Exists) ?? paths.FirstOrDefault();
        return path is null ? null : new(s, path, Path.Combine(Handheld.DataFolder, "settings", game.Profile.Id), () => IsOpen(game));
    }

    public TrophyList TrophiesOf(KnownGame game) => new(game.Profile, Path.Combine(Handheld.DataFolder, "trophies"));

    /// <summary>Asked before touching files, so it looks for real instead of trusting the last tick.</summary>
    public bool IsOpen(KnownGame game) => Active?.Profile.Id == game.Profile.Id || GameWatcher.Find([game], Handheld.Programs()) is not null;

    // --- watching ---

    /// <summary>Looks for games every two seconds until told to stop. Nothing that goes wrong may end it.</summary>
    public async Task Watch(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            do
            {
                try { Tick(); }
                catch (Exception e) when (e is not OperationCanceledException) { Message?.Invoke($"Algo ha fallado al buscar juegos: {e.Message}"); }
            }
            while (await timer.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) { }
    }

    public void Tick()
    {
        KnownGame? opened = null, closed = null;
        lock (_lock)
        {
            if (Active is { } game)
            {
                var (open, front) = Handheld.Look(_process);
                if (!open) { closed = game; Stop(); }
                else if (!front) Session?.Away();
            }
            else if (GameWatcher.Find(Games, Handheld.Programs()) is { } found)
            {
                opened = found.Game;
                Begin(found);
            }
        }
        if (opened is not null || closed is not null) ActiveChanged?.Invoke();
    }

    private void Begin(RunningGame running)
    {
        var id = running.Game.Profile.Id;
        Save(id, Saved(id) with { ExePath = running.ExePath });
        IReadOnlyList<string> mods = [.. ModsOf(running.Game)?.Installed().Select(m => m.Name) ?? []];
        (Active, _process) = (running.Game, running.ProcessId);
        var session = new GameSession(id, Saved(id).Plan, Handheld.Driver, Log, () => Handheld.Now(mods, running.Game.Build), Handheld.RefreshHz());
        session.Changed += s => Live?.Invoke(s);
        Session = session;
        session.Start();
        StartMeasuring();
    }

    /// <summary>Starts measuring the open game if Windows allows it.</summary>
    public void StartMeasuring()
    {
        if (Session is not { } session || _measuring is not null || Handheld.Permission() != Permission.Granted) return;
        try { _measuring = Handheld.Measure(_process, session.Add, why => Message?.Invoke(why)); }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Message?.Invoke($"No puedo medir: {e.Message}");
        }
    }

    private void Stop()
    {
        _measuring?.Dispose();
        _measuring = null;
        try { Session?.End(); }
        catch (Exception e) when (e is DriverException or IOException) { Message?.Invoke($"No he podido dejar el driver como estaba: {e.Message}"); }
        (Active, Session) = (null, null);
    }

    private void TryRestoreDriver()
    {
        try { if (Handheld.Driver?.Changed == true) Handheld.Driver.Restore(); }
        catch (Exception e) when (e is DriverException or IOException) { } // it will be tried again after the next game
    }

    private Dictionary<string, SavedGame> ReadSaved()
    {
        try { return File.Exists(_savedPath) ? JsonSerializer.Deserialize<Dictionary<string, SavedGame>>(File.ReadAllText(_savedPath)) ?? [] : []; }
        catch (JsonException) { return []; }
    }

    private static string Folder(string path) => Path.GetDirectoryName(path)!;

    public void Dispose()
    {
        lock (_lock) Stop();
        Handheld.Dispose();
    }
}
