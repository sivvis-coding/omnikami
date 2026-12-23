using System.Collections.Concurrent;
using System.Reflection;
using OmniKami.Games;
using OmniKami.Mods;
using OmniKami.Performance;
using OmniKami.Performance.Settings;
using OmniKami.Reports;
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
    private readonly Dictionary<string, TrophyProgress> _marks = [];
    private readonly ConcurrentDictionary<string, string> _programs = [];
    private readonly ConcurrentQueue<string> _told = [];
    private IDisposable? _measuring;
    private int _process, _measureFailures;

    public IHandheld Handheld { get; }
    public SessionLog Log { get; }
    public ReportBook Reports { get; }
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
    public void Tell(string message) => Message?.Invoke(message);
    /// <summary>The player has marked a trophy of the game with this id. The app and the widget may both be showing it.</summary>
    public event Action<string>? Marked;
    public void TellMarked(KnownGame game) => Marked?.Invoke(game.Profile.Id);
    /// <summary>The player has noted something that is wrong. Raised from any thread.</summary>
    public event Action? Noted;

    /// <summary>The last things the player has been told, with the hour. They go with what is noted.</summary>
    public IReadOnlyCollection<string> Told => _told;
    public void Remember(string message)
    {
        _told.Enqueue($"{DateTime.Now:H:mm} {message.ReplaceLineEndings(" ")}");
        while (_told.Count > 6) _told.TryDequeue(out _);
    }

    public GameHub(IHandheld handheld, IEnumerable<GameFolder>? builtIn = null)
    {
        Handheld = handheld;
        _builtIn = builtIn ?? BuiltInGames();
        Log = new(Path.Combine(handheld.DataFolder, "sessions.jsonl"));
        Reports = new(Path.Combine(handheld.DataFolder, "reports"), Cleaner.ForThisMachine());
        _savedPath = Path.Combine(handheld.DataFolder, "games.json");
        _saved = SafeFile.Read<Dictionary<string, SavedGame>>(_savedPath) ?? [];
        foreach (var id in SteamLibrary.NotGames) _saved.Remove(GameProfile.Generic("", "", id).Id); // v0.1.3 took them for games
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
        var added = _saved.Where(s => s.Value is { AddedName: not null, ExePath: not null })
            .Select(s => new KnownGame(GameProfile.Generic(s.Value.AddedName!, GameWatcher.FileName(s.Value.ExePath!), null), Folder(s.Value.ExePath!)));
        (Games, Errors) = ([.. KnownGame.From(catalog.Games, Handheld.SteamGames()), .. added], catalog.Errors);
    }

    /// <summary>Adds a program that is running as a game.</summary>
    public KnownGame Add(Program program)
    {
        var name = Path.GetFileNameWithoutExtension(GameWatcher.FileName(program.Path));
        var id = GameProfile.Slug(name);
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
            SafeFile.Write(_savedPath, _saved);
        }
    }

    /// <summary>Remembers the plan, and applies it at once if the game is open.</summary>
    public void SetPlan(KnownGame game, GamePlan plan)
    {
        Save(game.Profile.Id, Saved(game.Profile.Id) with { Plan = plan });
        if (Active?.Profile.Id == game.Profile.Id) Session?.SetPlan(plan);
    }

    public bool CanUndo(KnownGame game) =>
        SettingsOf(game)?.CanRestore == true || Saved(game.Profile.Id).Plan.Driver is not null || Active is null && Handheld.Driver?.Changed == true;

    /// <summary>Everything changed for this game goes back to how it was, except its mods and the chosen FPS.</summary>
    /// <returns>False if the driver still has something to put back.</returns>
    public bool Undo(KnownGame game)
    {
        SettingsOf(game)?.Restore();
        // While another game is open, what the driver has is for that one.
        bool ours = Active is null || Active.Profile.Id == game.Profile.Id;
        bool all = !ours || Handheld.Driver?.Restore() != false;
        SetPlan(game, Saved(game.Profile.Id).Plan with { Driver = null });
        return all;
    }

    /// <param name="facts">See <see cref="Facts.Now"/>.</param>
    public void Note(string text, IReadOnlyList<string> facts)
    {
        Reports.Add(text, facts);
        Noted?.Invoke();
    }

    // --- what each game has at hand ---

    /// <summary>Folder of the game's program, or null if it has never been seen and cannot be found.</summary>
    public string? ProgramFolder(KnownGame game)
    {
        if (Saved(game.Profile.Id).ExePath is { } seen && File.Exists(seen)) return Folder(seen);
        // Looking through a whole game takes a while, and this is asked all the time.
        if (_programs.TryGetValue(game.Profile.Id, out var before) && File.Exists(before)) return Folder(before);
        if (game.Folder is not { } root || game.Profile.Exe.Length == 0 || !Directory.Exists(root)) return null;
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        if (game.Profile.Exes.SelectMany(exe => Directory.EnumerateFiles(root, exe, options)).FirstOrDefault() is not { } found) return null;
        _programs[game.Profile.Id] = found;
        return Folder(found);
    }

    public ModInstaller? ModsOf(KnownGame game) =>
        ProgramFolder(game) is { } folder ? new(folder, Path.Combine(Handheld.DataFolder, "mods", game.Profile.Id), () => IsOpen(game)) : null;

    /// <summary>Ids of the recommended mods that are in the game, whoever put them there.</summary>
    public IReadOnlyList<string> ModIds(KnownGame game) => ModsOf(game)?.Present(game.Profile.Mods) ?? [];

    /// <summary>Null when the game folder does not say where its options are.</summary>
    public GameSettings? SettingsOf(KnownGame game)
    {
        if (game.Profile.Settings is not { } s) return null;
        var program = ProgramFolder(game);
        var paths = game.Profile.SettingsPaths(Saved(game.Profile.Id).ExePath is { } seen ? GameWatcher.FileName(seen) : null)
            .Select(p => Handheld.Resolve(p, program)).OfType<string>().ToArray();
        var path = paths.FirstOrDefault(File.Exists) ?? paths.FirstOrDefault();
        return path is null ? null : new(s, path, Path.Combine(Handheld.DataFolder, "settings", game.Profile.Id), () => IsOpen(game));
    }

    public TrophyList TrophiesOf(KnownGame game)
    {
        var (id, folder) = (game.Profile.Id, Path.Combine(Handheld.DataFolder, "trophies"));
        lock (_lock)
        {
            if (!_marks.TryGetValue(id, out var marks)) _marks[id] = marks = new(TrophyList.ProgressPath(folder, id));
            return new(game.Profile, folder, marks);
        }
    }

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
                catch (Exception e) when (e is not OperationCanceledException) { Message?.Invoke(Trouble.Text(e)); }
            }
            while (await timer.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) { }
    }

    public void Tick()
    {
        bool changed = true;
        // Slow, so nobody waits for it. And what cannot be seen is not being played, though it is in the folder of a game.
        var programs = Active is null ? Handheld.Programs().Where(p => p.HasWindow || p.InFront).ToArray() : [];
        lock (_lock)
        {
            if (Active is null)
            {
                if (GameWatcher.Find(Games, programs) is { } found) Begin(found);
                else changed = false;
            }
            else
            {
                var (open, front) = Handheld.Look(_process);
                bool away = front?.Id != _process;
                // The first one to open may have been a launcher, or a game that is still there while another is played.
                if (away && front is not null && GameWatcher.Find(Games, [front]) is { } played) { Stop(); Begin(played); }
                else if (!open) Stop();
                else
                {
                    changed = false;
                    if (away) Session?.Away();
                    else if (_measuring is null && _measureFailures is > 0 and < 3) StartMeasuring();
                }
            }
        }
        if (changed) ActiveChanged?.Invoke();
    }

    private void Begin(RunningGame running)
    {
        var id = running.Game.Profile.Id;
        IReadOnlyList<string> mods = [], byHand = [];
        try
        {
            Save(id, Saved(id) with { ExePath = running.ExePath });
            if (ModsOf(running.Game) is { } installer)
            {
                mods = [.. installer.Installed().Select(m => m.Name)];
                // Each unknown file by itself, so that a new one can be told from those that were already there.
                byHand = [.. installer.ByHand(running.Game.Profile.Mods).SelectMany(m => m.Mod is { } known ? [known.Name] : m.Files.Select(f => Path.GetFileName(f)))];
            }
        }
        catch (Exception e) when (Trouble.Expected(e)) { Message?.Invoke(Trouble.Text(e)); } // no reason to leave the game without its limit
        (Active, _process) = (running.Game, running.ProcessId);
        var session = new GameSession(id, Saved(id).Plan, Handheld.Driver, Log, () => Handheld.Now(mods, running.Game.Build) with { ModsByHand = byHand }, Handheld.RefreshHz());
        session.Changed += s => Live?.Invoke(s);
        Session = session;
        session.Start();
        _measureFailures = 0;
        StartMeasuring();
    }

    /// <summary>Starts measuring the open game if Windows allows it.</summary>
    private void StartMeasuring()
    {
        if (Session is not { } session || _measuring is not null || Handheld.Permission() != Permission.Granted) return;
        try { _measuring = Handheld.Measure(_process, session.Add, why => MeasuringStopped(session, why)); }
        catch (Exception e) when (Trouble.Expected(e))
        {
            _measureFailures++;
            Message?.Invoke($"No puedo medir. {Trouble.Text(e)}");
        }
    }

    // Comes from the thread that measures. The next tick tries again, a few times.
    private void MeasuringStopped(GameSession session, string why)
    {
        lock (_lock)
        {
            if (Session != session) return;
            _measuring?.Dispose();
            _measuring = null;
            _measureFailures++;
        }
        Message?.Invoke(why);
    }

    private void Stop()
    {
        _measuring?.Dispose();
        _measuring = null;
        try { Session?.End(); }
        catch (Exception e) when (Trouble.Expected(e)) { Message?.Invoke($"No he podido dejar el driver como estaba. {Trouble.Text(e)}"); }
        (Active, Session) = (null, null);
    }

    private void TryRestoreDriver()
    {
        try { if (Handheld.Driver?.Changed == true) Handheld.Driver.Restore(); }
        catch (Exception e) when (Trouble.Expected(e)) { } // it will be tried again after the next game
    }

    private static string Folder(string path) => Path.GetDirectoryName(path)!;

    public void Dispose()
    {
        lock (_lock) Stop();
        Handheld.Dispose();
    }
}
