using System.Collections.Concurrent;
using System.Reflection;
using SoraKami.Games;
using SoraKami.Mods;
using SoraKami.Performance;
using SoraKami.Performance.Settings;
using SoraKami.Reports;
using SoraKami.Trophies;
using SoraKami.Windows;

namespace SoraKami.App;

/// <summary>What is remembered about a game between sessions.</summary>
/// <param name="ExePath">Where its program was seen running.</param>
/// <param name="AddedName">Set for games the player added by hand.</param>
/// <param name="Before">The plan to go back to, if the limit is not the one that the player had picked by hand.</param>
/// <param name="Restore">When it is closed, its own options go back to how they were,</param>
/// <param name="Later">and then these are changed.</param>
/// <param name="Trial">The last change, until the player knows whether it has helped.</param>
/// <param name="Mode">What goes first, while nothing else has been chosen after it,</param>
/// <param name="Since">and when that was picked.</param>
/// <param name="Enough">The fewest watts with which it held a limit.</param>
/// <param name="Battery">What of it is not the same without the charger is for playing with the battery.</param>
/// <param name="Other">That, the other way. Null if nothing has been chosen there: then what is chosen here is for both.</param>
public sealed record SavedGame(GamePlan Plan, string? ExePath = null, string? AddedName = null,
    GamePlan? Before = null, bool Restore = false, IReadOnlyDictionary<Option, string>? Later = null, Trial? Trial = null, PlayMode? Mode = null, DateTimeOffset? Since = null, Enough? Enough = null,
    bool Battery = false, PowerChoice? Other = null)
{
    private PowerChoice Chosen => new(Plan.Target, Plan.Auto, Plan.Free, Plan.Saving, Before, Mode, Since, Enough);

    /// <summary>How it is with the battery, or with the charger.</summary>
    public SavedGame On(bool battery)
    {
        if (battery == Battery) return this;
        var (here, there) = (Chosen, Other ?? Chosen);
        return this with
        {
            Plan = Plan with { Target = there.Target, Auto = there.Auto, Free = there.Free, Saving = there.Saving },
            Before = there.Before, Mode = there.Mode, Since = there.Since, Enough = there.Enough,
            Trial = there.Target == here.Target ? Trial : null, // with another limit nobody could tell what has helped
            Battery = battery,
            Other = here == PowerChoice.None || here == Other ? null : here,
        };
    }

    /// <summary>The graphics and the driver are the same with the battery and with the charger, so a mode is for both.</summary>
    /// <param name="mode">The one just picked, if it is that.</param>
    public SavedGame Both(PlayMode? mode) => Other is null ? this : this with
    {
        Other = mode is null ? Other with { Mode = null } : Chosen with { Saving = Other.Saving, Enough = Other.Enough },
    };
}
public sealed record Enough(int Fps, int Watts);

/// <summary>What is not the same with the battery as with the charger.</summary>
public sealed record PowerChoice(int? Target, bool Auto, bool Free, bool Saving, GamePlan? Before, PlayMode? Mode, DateTimeOffset? Since, Enough? Enough)
{
    public static PowerChoice None { get; } = new(null, true, false, false, null, null, null, null);
    public PowerChoice Undone() => this with { Target = (Before ?? new(Target)).Target, Free = Before?.Free ?? Free, Before = null, Saving = false, Mode = null };
}

/// <summary>
/// Joins the modules: knows the games, notices when one opens or closes and runs its session.
/// <see cref="Tick"/> does the watching and must be called every couple of seconds.
/// </summary>
public sealed class GameHub : IDisposable
{
    private readonly IEnumerable<GameFolder> _builtIn;
    private readonly string _savedPath;
    private readonly Dictionary<string, SavedGame> _saved;
    private readonly Lock _lock = new(), _reloading = new();
    private readonly Dictionary<string, TrophyProgress> _marks = [];
    private readonly ConcurrentDictionary<string, string> _programs = [];
    private readonly ConcurrentQueue<string> _told = [];
    private IDisposable? _measuring;
    private int _looks, _idle, _measureFailures;
    private RunningGame? _running;
    private bool _battery;
    private int _turned; // looks in a row in which it was the other way
    private bool _waiting = true; // for its game to be closed, perhaps since the last time the app was open

    public IHandheld Handheld { get; }
    public SessionLog Log { get; }
    public ReportBook Reports { get; }
    public IReadOnlyList<KnownGame> Games { get; private set; } = [];
    public IReadOnlyList<GameError> Errors { get; private set; } = [];

    /// <summary>The game that is open now.</summary>
    public KnownGame? Active => _running?.Game;
    /// <summary>The program of that game.</summary>
    public int? ActiveProcess => _running?.ProcessId;
    public GameSession? Session { get; private set; }

    /// <summary>A game was opened or closed. Raised from any thread.</summary>
    public event Action? ActiveChanged;
    /// <summary>One was installed or removed.</summary>
    public event Action? GamesChanged;
    /// <summary>New measurements, or something to tell the player. Raised from any thread.</summary>
    public event Action<LiveState>? Live;
    /// <summary>What is agreed on for the game with this id is another thing now, whoever has changed it. The app and the widget may both be showing it. Raised from any thread.</summary>
    public event Action<string>? PlanChanged;
    public event Action<string>? Message;
    /// <summary>What this message said is no longer so. Raised from any thread.</summary>
    public event Action<string>? Over;
    public void Tell(string message) => Message?.Invoke(message);
    private int _changing;
    /// <summary>The files of a game are being put or taken out, whatever the screen shows now.</summary>
    public bool ChangingMods => Volatile.Read(ref _changing) > 0;
    public void ModsChange(bool begins) => Interlocked.Add(ref _changing, begins ? 1 : -1);

    /// <summary>Where the mods are unpacked. What is there when SoraKami starts was left by one that ended half way.</summary>
    public string Unpacking => Path.Combine(Handheld.DataFolder, "unpack");
    public void Tidy()
    {
        try { if (Directory.Exists(Unpacking)) foreach (var left in Directory.GetDirectories(Unpacking)) Directory.Delete(left, recursive: true); }
        catch (Exception e) when (Trouble.Expected(e)) { } // the next time
    }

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
    /// <summary>What only helps whoever mends it goes with what is noted, and not on the screen. Once, however many times it happens.</summary>
    private void RememberWhy(string detail)
    {
        if (!_told.Any(t => t.EndsWith(detail, StringComparison.Ordinal))) Remember($"Detalle técnico: {detail}");
    }

    public GameHub(IHandheld handheld, IEnumerable<GameFolder>? builtIn = null)
    {
        Handheld = handheld;
        _battery = handheld.OnBattery;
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
        using var one = _reloading.EnterScope(); // or an older look could hide the game that was just added
        var catalog = GameCatalog.Load(_builtIn, GameFolder.InDirectory(Path.Combine(Handheld.DataFolder, "games")));
        // Of these only the program is known. Its folder is not the one of the game: there may be more of it above.
        KnownGame[] added;
        lock (_lock)
            added = [.. _saved.Where(s => s.Value is { AddedName: not null, ExePath: not null })
                .Select(s => new KnownGame(GameProfile.Generic(s.Value.AddedName!, GameWatcher.FileName(s.Value.ExePath!), null)))];
        (Games, Errors) = ([.. KnownGame.From(catalog.Games, Handheld.SteamGames()), .. added], catalog.Errors);
    }

    /// <summary>In Steam, or where it was seen running the last time.</summary>
    public bool IsInstalled(KnownGame game) => game.Folder is not null || Saved(game.Profile.Id).ExePath is { } seen && File.Exists(seen);

    /// <summary>Opens it. That it is open is seen later, as when the player does it.</summary>
    /// <exception cref="PlayerException">It cannot be found any more.</exception>
    public void Play(KnownGame game)
    {
        // What a game may take to be seen: pressing again meanwhile would open two.
        if (_opening is var (id, since) && id == game.Profile.Id && Environment.TickCount64 - since < 15_000) return;
        if (game is { Folder: not null, Profile.SteamAppId: { } app }) Handheld.PlayOnSteam(app);
        else if (Saved(game.Profile.Id).ExePath is { } seen && File.Exists(seen)) Handheld.Play(seen);
        else throw new PlayerException($"No encuentro {game.Profile.Name}. Ábrelo una vez como siempre y ya sabré dónde está.");
        _opening = (game.Profile.Id, Environment.TickCount64);
    }
    private (string Id, long Since)? _opening;

    /// <summary>Closes the open game, changes what was waiting for that, and opens it again. What the player has not saved is lost, so they have to be asked first.</summary>
    /// <returns>What to tell the player.</returns>
    public string Restart(KnownGame game)
    {
        lock (_lock)
        {
            if (_running is not { } running || running.Game.Profile.Id != game.Profile.Id) return "El juego ya está cerrado.";
            _again = new(game, Environment.TickCount64) { Told = !Handheld.Close(running.ProcessId) };
            return _again.Told ? CloseIt : "Cerrando el juego. Lo abro otra vez en cuanto esté.";
        }
    }
    private const string CloseIt = "El juego no se deja cerrar desde aquí. Ciérralo tú desde su menú, y yo lo abro otra vez con los cambios.";
    /// <summary>It is being closed to open it again.</summary>
    public bool Restarting => _again is not null;
    private Again? _again;
    private sealed class Again(KnownGame game, long since)
    {
        public KnownGame Game { get; } = game;
        public long Since { get; } = since;
        public bool Told { get; set; }
        /// <summary>Times that it has been looked at and was closed.</summary>
        public int Closed { get; set; }
    }
    /// <summary>Steam takes a moment to see that a game has been closed, and until then it does not open it.</summary>
    private const int Rest = 3;

    // It may ask whether to save, or take its time. After some minutes the player is on to something else.
    private void OpenAgain(bool open)
    {
        if (_again is not { } again) return;
        var waited = Environment.TickCount64 - again.Since;
        if (waited > 180_000) _again = null;
        else if (open)
        {
            if (waited > 20_000 && !again.Told) { again.Told = true; Tell(CloseIt); }
        }
        else if (!_waiting && ++again.Closed >= Rest)
        {
            _again = null;
            try { Play(again.Game); }
            catch (Exception e) when (Trouble.Expected(e)) { Tell(Trouble.Text(e)); }
        }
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

    public SavedGame Saved(string id) { lock (_lock) return (_saved.GetValueOrDefault(id) ?? new(new())).On(_battery); }

    private void Save(string id, SavedGame game)
    {
        lock (_lock)
        {
            if (Saved(id) == game) return; // a game that has just been opened needs the disk more
            SafeFile.Write(_savedPath, new Dictionary<string, SavedGame>(_saved) { [id] = game }); // if it cannot be, nothing has changed
            _saved[id] = game;
        }
    }

    private string CallPath => Path.Combine(Handheld.DataFolder, "call.json");
    /// <summary>What calls SoraKami from a game.</summary>
    public Calls Calls
    {
        get => _calls ??= SafeFile.Read<Calls>(CallPath) is { Open.IsFine: true, Talk: null or { IsFine: true }, Clash: false } saved ? saved : Calls.Default;
        set { SafeFile.Write(CallPath, value); _calls = value; }
    }
    private Calls? _calls;

    private string XboxStartPath => Path.Combine(Handheld.DataFolder, "started-in-xbox-mode");
    /// <summary>Windows has opened it in Xbox mode since the player asked for it. Whether it is on that list cannot be asked, but this is better: it has worked.</summary>
    public bool StartedInXboxMode
    {
        get => File.Exists(XboxStartPath);
        set { if (value) SafeFile.Write(XboxStartPath, true); else if (File.Exists(XboxStartPath)) File.Delete(XboxStartPath); } // before the first start its folder may not be there
    }

    private string AdultModsPath => Path.Combine(Handheld.DataFolder, "adult-mods");
    /// <summary>The player is of age, and wants the mods of Nexus that are only for adults with the others.</summary>
    public bool AdultMods
    {
        get => File.Exists(AdultModsPath);
        set { if (value) SafeFile.Write(AdultModsPath, true); else if (File.Exists(AdultModsPath)) File.Delete(AdultModsPath); }
    }

    /// <summary>Null while that game is closed.</summary>
    public GameSession? SessionOf(KnownGame game) => Active?.Profile.Id == game.Profile.Id ? Session : null;

    /// <summary>What has been agreed on for a game and is still so.</summary>
    public GamePlan PlanOf(KnownGame game) => Still(game, Saved(game.Profile.Id).Plan);

    // While the game is open somebody else may have changed the driver, and that is what the player wants now.
    private GamePlan Still(KnownGame game, GamePlan plan) => plan.Driver is null ? plan : plan.Without(Theirs(game));
    private DriverState Theirs(KnownGame game)
    {
        try { return SessionOf(game) is not null && Handheld.Driver is { } driver ? driver.Theirs(driver.Read()) : new(); }
        catch (DriverException) { return new(); }
    }

    // The limit picked by hand, for when that is not the one of the next plan.
    private static GamePlan? ByHand(SavedGame saved, GamePlan next) => (saved.Before ?? saved.Plan) is var theirs && theirs.Target == next.Target ? null : theirs;

    /// <summary>Remembers what the player has picked by hand, and applies it at once if the game is open.</summary>
    /// <param name="limit">They have picked the limit, and not something else.</param>
    public void SetPlan(KnownGame game, GamePlan plan, bool limit = true)
    {
        lock (_lock)
        {
            var saved = Saved(game.Profile.Id);
            var then = saved with
            {
                Plan = plan,
                Before = plan.Target == saved.Plan.Target && saved.Before is { } before ? before with { Auto = plan.Auto } : null, // the automatic does not make it theirs
                Trial = plan == saved.Plan ? saved.Trial : null, // with something else changed nobody could tell what has helped
                Mode = plan with { Saving = saved.Plan.Saving } == saved.Plan ? saved.Mode : null,
            };
            Save(game.Profile.Id, plan.Driver == saved.Plan.Driver ? then : then.Both(null));
            SessionOf(game)?.SetPlan(plan, limit);
        }
        PlanChanged?.Invoke(game.Profile.Id);
    }

    // --- changes that are agreed on ---

    /// <summary>How a game is, counting what has been agreed on as done.</summary>
    /// <param name="say">Gets what is wrong with whatever cannot be read. The rest is still worth knowing.</param>
    public Situation SituationOf(KnownGame game, Action<string> say)
    {
        var (saved, session) = (Saved(game.Profile.Id), SessionOf(game));
        var driver = Try(() => Handheld.Driver?.Read()) ?? new();
        var plan = session is null ? saved.Plan : saved.Plan.Without(Handheld.Driver?.Theirs(driver) ?? new());
        if (session is null && plan.Driver is { } planned) driver = planned.Or(driver); // how it will be once the game opens
        var own = Try(() => SettingsOf(game)?.Read()) ?? new Dictionary<Option, string>();
        var agreed = (saved.Restore ? Try(() => SettingsOf(game)?.Read(restored: true)) ?? own : own)
            .With(saved.Later).With(saved.Later is null ? null : game.Profile.Settings?.WithEveryChange);
        var stats = session?.Going ?? (Log.Read(game.Profile.Id) is [.., var last] ? last.Stats : FrameStats.Empty);
        return new(game.Profile, stats, driver, agreed, plan, Handheld.Helpers(), Try(() => ModIds(game)) ?? [], own,
            session?.State.Screen == ScreenMode.Exclusive, session?.Escapes == true);

        T? Try<T>(Func<T?> read) where T : class
        {
            try { return read(); }
            catch (Exception e) when (Trouble.Expected(e)) { say(Trouble.Text(e)); return null; }
        }
    }

    /// <summary>Whether what has been measured is from after its mode was picked. The graphics only change with the game closed.</summary>
    public bool Tried(KnownGame game) => Saved(game.Profile.Id) is { Mode: not null, Later: null, Since: { } since }
        && (SessionOf(game) is { } session ? session.Began : Log.Read(game.Profile.Id) is [.., var last] ? last.Start : since) > since;

    /// <summary>The player wants to see what does not fit in two buttons.</summary>
    public bool MoreOptions { get; set; }

    /// <summary>Whether the game is still open and nobody has changed anything since <paramref name="saved"/> was read.</summary>
    public bool Stands(KnownGame game, SavedGame saved) => SessionOf(game) is not null && Saved(game.Profile.Id) with { ExePath = saved.ExePath } == saved;

    /// <summary>Makes the changes: at once what can be, and the rest when the game is closed.</summary>
    /// <param name="now">What the player was looking at when they agreed.</param>
    /// <returns>How it was, for <see cref="Return"/>.</returns>
    /// <param name="mode">It is all that this mode asks for.</param>
    public SavedGame Carry(KnownGame game, Proposal proposal, Situation now, PlayMode? mode = null)
    {
        SavedGame was;
        lock (_lock)
        {
            var (saved, session, theirs) = (Saved(game.Profile.Id), SessionOf(game), Theirs(game));
            // Somebody else may have changed the driver while the player was thinking about it. That stays, unless it is what they have agreed on.
            (proposal, now) = (proposal.Without(theirs, now.Plan), now with { Plan = now.Plan.Without(theirs) });
            saved = saved with { Plan = now.Plan, Trial = saved.Trial is { } trial ? trial with { OldPlan = trial.OldPlan.Without(theirs) } : null };
            // Something else that nobody could judge is going to change with it.
            bool mixed = saved is { Later: not null, Trial: null } || saved.Restore && proposal.Set.Count > 0;
            var then = saved with
            {
                Plan = proposal.Plan,
                Before = ByHand(saved, proposal.Plan),
                Later = proposal.Set.Count == 0 ? saved.Later : saved.Later.With(proposal.Set),
                Trial = mixed ? null : Trial.Of(proposal, now, session?.Lately(), saved.Trial),
                Mode = mode, Since = mode is null ? null : DateTimeOffset.Now,
            };
            Save(game.Profile.Id, mode is null && proposal.Set.Count == 0 && proposal.Plan.Driver == saved.Plan.Driver ? then : then.Both(mode));
            Put(session, proposal.Plan, saved.Plan);
            _waiting = true;
            was = saved;
        }
        PlanChanged?.Invoke(game.Profile.Id);
        return was;
    }

    /// <summary>
    /// As if the last change had never been agreed on, except for what somebody else has changed since. Only until its game is closed:
    /// then what was waiting has been done.
    /// </summary>
    public void Return(KnownGame game, SavedGame before)
    {
        lock (_lock)
        {
            if (SessionOf(game) is not { } session) return;
            before = before.On(_battery); // it may have been plugged in since
            var (saved, plan) = (Saved(game.Profile.Id), Still(game, before.Plan));
            Save(game.Profile.Id, before with { Plan = plan, ExePath = saved.ExePath });
            Put(session, plan, saved.Plan, back: true);
        }
        PlanChanged?.Invoke(game.Profile.Id);
    }

    // The same plan too, if the driver did not obey the last time.
    private static void Put(GameSession? session, GamePlan plan, GamePlan before, bool back = false)
    {
        if (plan != before || session?.Failed is not null) session?.SetPlan(plan, limit: false, back);
    }

    /// <summary>What has been judged is taken back, and what had been changed before stays. The options of the game, when it is closed.</summary>
    public void TakeBack(KnownGame game)
    {
        lock (_lock)
        {
            var saved = Saved(game.Profile.Id);
            if (saved.Trial is not { } trial) return;
            Return(game, saved with
            {
                Plan = trial.OldPlan, Before = ByHand(saved, trial.OldPlan),
                Later = trial.OldSet.Count > 0 ? trial.OldSet : null, Trial = null, Mode = null,
            });
        }
    }

    /// <summary>Whether the last change has helped. Null while there is not enough play to tell.</summary>
    public Outcome? Judge(KnownGame game) =>
        Saved(game.Profile.Id) is { Trial: { } trial, Later: null } && SessionOf(game)?.Lately() is { } lately ? trial.Judge(lately) : null;

    /// <summary>The last change stays without being judged any more: the player is happy with it, or nobody could tell.</summary>
    public void Keep(KnownGame game) { lock (_lock) Save(game.Profile.Id, Saved(game.Profile.Id) with { Trial = null }); }

    public bool CanUndo(KnownGame game) => Saved(game.Profile.Id) is { Before: not null } or { Later: not null } or { Plan.Driver: not null } or { Plan.Saving: true } or { Other.Saving: true } || SessionOf(game) is { Failed: not null }
        || !Saved(game.Profile.Id).Restore && SettingsOf(game)?.CanRestore == true || Active is null && Handheld.Driver?.Changed == true;

    /// <summary>Everything changed for this game goes back to how it was, except its mods and the FPS picked by hand.</summary>
    /// <returns>What to tell the player.</returns>
    public string Undo(KnownGame game)
    {
        string told;
        lock (_lock)
        {
            var (saved, settings) = (Saved(game.Profile.Id), SettingsOf(game));
            bool later = settings?.CanRestore == true && IsOpen(game);
            if (!later) settings?.Restore();
            var plan = (saved.Before ?? saved.Plan) with { Driver = null, Saving = false };
            Save(game.Profile.Id, saved with { Plan = plan, Before = null, Restore = later, Later = null, Trial = null, Mode = null, Other = saved.Other?.Undone() });
            _waiting = true;
            string? failed = null;
            if (SessionOf(game) is { } session)
            {
                session.SetPlan(plan, limit: false, back: true);
                failed = session.Failed;
            }
            // While another game is open, what the driver has is for that one.
            else if (Active is null && Handheld.Driver?.Restore() == false) failed = "El driver no me deja leer uno de sus ajustes. Lo intentaré otra vez al cerrar el próximo juego.";
            told = failed ?? (later ? "Hecho. Los gráficos del propio juego vuelven a estar como antes en cuanto lo cierres." : "Todo vuelve a estar como antes.");
        }
        PlanChanged?.Invoke(game.Profile.Id);
        return told;
    }

    // What had to wait until its game was closed. If something goes wrong, it waits for the next one that is, or for the app to start again.
    private void Finish()
    {
        _waiting = false;
        foreach (var game in Games)
        {
            var (id, name, saved) = (game.Profile.Id, game.Profile.Name, Saved(game.Profile.Id));
            if (saved is { Restore: false, Later: null }) continue;
            if (IsOpen(game)) { _waiting = true; continue; } // out of sight, or nobody would be asking
            try
            {
                if (SettingsOf(game) is not { } settings) throw new SettingsException("Abre el juego una vez para que sepa dónde está.");
                if (saved.Restore) settings.Restore();
                bool none = saved.Later is { } set && settings.Apply(set).Count == set.Count;
                Save(id, saved with { Restore = false, Later = null, Trial = none || saved.Restore ? null : saved.Trial }); // with two things changed, nobody could tell
                Tell(none ? $"Esta versión de {name} no tiene los ajustes que íbamos a cambiar."
                    : saved.Later is null ? $"Los gráficos de {name} vuelven a estar como antes." : $"Ya he cambiado los gráficos de {name}. Lo verás la próxima vez que lo abras.");
            }
            catch (Exception e) when (Trouble.Expected(e)) { Tell($"No he podido cambiar los gráficos de {name}. Lo intentaré otra vez al cerrar el próximo juego. {Trouble.Text(e)}"); }
        }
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
        ProgramFolder(game) is { } folder ? new(folder, Path.Combine(Handheld.DataFolder, "mods", game.Profile.Id), () => IsOpen(game), game.Folder, () => Handheld.HasVortex) : null;

    /// <summary>Ids of the recommended mods that are in the game, whoever put them there.</summary>
    public IReadOnlyList<string> ModIds(KnownGame game) => ModsOf(game)?.Present(game.Profile.Mods) ?? [];

    /// <summary>Null when the game folder does not say where its options are.</summary>
    public GameSettings? SettingsOf(KnownGame game)
    {
        if (game.Profile.Settings is not { } s) return null;
        var program = ProgramFolder(game);
        var (written, path) = game.Profile.SettingsPaths(Saved(game.Profile.Id).ExePath is { } seen ? GameWatcher.FileName(seen) : null)
            .Select(p => (p, Handheld.Resolve(p, program))).OrderByDescending(f => File.Exists(f.Item2)).FirstOrDefault(f => f.Item2 is not null);
        return path is null ? null : new(s with { Path = written }, path, Path.Combine(Handheld.DataFolder, "settings", game.Profile.Id), () => IsOpen(game));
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
        Turn();
        bool changed = true;
        // Slow, so nobody waits for it. And what cannot be seen is not being played, though it is in the folder of a game.
        var programs = Active is null ? Handheld.Programs().Where(p => p.HasWindow || p.InFront).ToArray() : [];
        lock (_lock)
        {
            if (_running is not { } running)
            {
                if (GameWatcher.Find(Games, programs) is { } found) Begin(found);
                else
                {
                    changed = false;
                    if (_waiting) Finish();
                    OpenAgain(open: false);
                }
            }
            else
            {
                var (open, front) = Handheld.Look(running.ProcessId);
                bool away = front?.Id != running.ProcessId;
                // The first one to open may have been a launcher, or a game that is still there while another is played.
                if (away && front is not null && GameWatcher.Find(Games, [front]) is { } played) { Stop(); Begin(played); }
                else if (!open) Stop();
                else
                {
                    changed = false;
                    Session?.Look();
                    OpenAgain(open: true);
                    if (away) Session?.Away(panel: front?.Id == Environment.ProcessId);
                    else Session?.Here();
                    if (!away && _measuring is null && _measureFailures is > 0 and < 3) StartMeasuring();
                    // Nobody looks at a launcher for a minute, so this is the program that mods go beside.
                    if (!away && ++_looks % 15 == 0) Session?.OnScreen(Handheld.RefreshHz());
                    if (!away && _looks == 30) Save(running.Game.Profile.Id, Saved(running.Game.Profile.Id) with { ExePath = running.ExePath });
                }
            }
        }
        if (changed) ActiveChanged?.Invoke();
        // It is open for days, and games come and go. Without this a new one would not even be recognised.
        else if (Active is null && ++_idle % 30 == 0) LookForGames();
    }

    // For the plug. While it goes in it may come and go, so once is not enough.
    private void Turn()
    {
        _turned = Handheld.OnBattery != _battery ? _turned + 1 : 0;
        if (_turned < 2) return;
        string[] others;
        string? told = null;
        lock (_lock)
        {
            KeepEnough();
            var before = _saved.Keys.ToDictionary(id => id, Saved);
            (_battery, _turned) = (!_battery, 0);
            others = [.. before.Where(b => Saved(b.Key) is var now && (now.Plan, now.Mode, now.Other) != (b.Value.Plan, b.Value.Mode, b.Value.Other)).Select(b => b.Key)];
            if (_running is { } running && Session is { } session)
            {
                var (then, now) = (before.GetValueOrDefault(running.Game.Profile.Id)?.Plan, Saved(running.Game.Profile.Id));
                session.Turn(Still(running.Game, now.Plan), now.Enough is { } enough ? (enough.Fps, enough.Watts) : null);
                if (then is not null && then != now.Plan) told = session.Failed ?? $"Ahora {With(_battery)}: {Say(now.Plan.Target, now.Plan.Saving)}.";
            }
        }
        if (told is not null) Tell(told);
        foreach (var id in others) PlanChanged?.Invoke(id);
    }

    public static string With(bool battery) => battery ? "con batería" : "con el cargador";
    public static string Say(int? fps, bool saving) => $"{(fps is { } f ? $"{f} FPS" : "sin límite de FPS")}{(saving ? ", ahorrando vatios" : "")}";

    private void KeepEnough()
    {
        try { if (Session?.Enough is var (fps, watts) && _running is { Game.Profile.Id: var id }) Save(id, Saved(id) with { Enough = new(fps, watts) }); }
        catch (Exception e) when (Trouble.Expected(e)) { } // it will be looked for again
    }

    private void LookForGames()
    {
        var before = Games;
        try { Reload(); }
        catch (Exception e) when (Trouble.Expected(e)) { return; } // Steam may be writing its files
        if (!Games.Select(g => (g.Profile.Id, g.Folder)).SequenceEqual(before.Select(g => (g.Profile.Id, g.Folder)))) GamesChanged?.Invoke();
    }

    private void Begin(RunningGame running)
    {
        var id = running.Game.Profile.Id;
        (_opening, _again) = (null, null);
        IReadOnlyList<string> mods = [], byHand = [];
        try
        {
            // Without a name to go by it may be a launcher.
            if (running.Game.Profile.Exe.Length > 0 || ProgramFolder(running.Game) is null) Save(id, Saved(id) with { ExePath = running.ExePath });
            if (ModsOf(running.Game) is { } installer) (mods, byHand) = ([.. installer.Installed().Select(m => m.Name)], installer.NamesByHand(running.Game.Profile.Mods));
        }
        catch (Exception e) when (Trouble.Expected(e)) { Message?.Invoke(Trouble.Text(e)); } // no reason to leave the game without its limit
        (_running, _looks) = (running, 0);
        var session = new GameSession(id, Saved(id).Plan, Handheld.Driver, Log, () => Handheld.Now(mods, running.Game.Build) with { ModsByHand = byHand }, Handheld.RefreshHz(),
            Handheld.Power, Saved(id).Enough is { } enough ? (enough.Fps, enough.Watts) : null);
        bool ours = true;
        session.Changed += s =>
        {
            Live?.Invoke(s);
            // Where they will find it, whatever they open next. What was never asked for here is not a loss.
            if (ours && !session.Limits && session.Failed is null && s.Plan is { Target: not null } or { Free: true }) Tell(s.Message);
            ours = session.Limits;
        };
        Session = session;
        session.Start();
        _measureFailures = 0;
        StartMeasuring();
    }

    /// <summary>Starts measuring the open game if Windows allows it.</summary>
    private void StartMeasuring()
    {
        if (Session is not { } session || _running is not { } running || _measuring is not null || Handheld.Permission() != Permission.Granted) return;
        try { _measuring = Handheld.Measure(running.ProcessId, Measured, (told, why) => MeasuringStopped(session, told, why)); }
        catch (Exception e) when (Trouble.Expected(e))
        {
            _measureFailures++;
            Message?.Invoke(_notMeasuring = $"No puedo medir. {Trouble.Text(e)}");
        }
        void Measured(Frame frame)
        {
            if (_notMeasuring is not null) MeasuringIsBack();
            session.Add(frame);
        }
    }

    private volatile string? _notMeasuring; // what the player has been told about it, while it is so
    private void MeasuringIsBack() { if (Interlocked.Exchange(ref _notMeasuring, null) is { } told) Over?.Invoke(told); }

    // Comes from the thread that measures. The next tick tries again, a few times.
    private void MeasuringStopped(GameSession session, string told, string? why)
    {
        lock (_lock)
        {
            if (Session != session) return;
            _measuring?.Dispose();
            _measuring = null;
            KeepEnough();
            session.Unmeasured();
            _measureFailures++;
            if (why is not null) told += _measureFailures < 3 ? " Lo intento otra vez." : " Para volver a intentarlo, cierra el juego y ábrelo otra vez.";
            _notMeasuring = told;
        }
        if (why is not null) RememberWhy(why);
        Message?.Invoke(told);
    }

    private void Stop()
    {
        KeepEnough();
        _measuring?.Dispose();
        _measuring = null;
        MeasuringIsBack(); // or there is nothing to measure
        string? failed = null;
        try { Session?.End(); }
        catch (Exception e) when (Trouble.Expected(e)) { failed = $"{(Handheld.Driver?.Changed == true ? "No he podido dejar el driver como estaba" : Handheld.Power?.Changed == true ? "No he podido devolver los vatios. Elige otra vez tu modo en Armoury Crate" : "No he podido guardar cómo ha ido")}. {Trouble.Text(e)}"; }
        (_running, Session, _waiting) = (null, null, true);
        if (failed is not null) Message?.Invoke(failed); // it is not only of that game
    }

    private void TryRestoreDriver()
    {
        try { Handheld.Power?.Restore(); }
        catch (Exception e) when (Trouble.Expected(e)) { }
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
