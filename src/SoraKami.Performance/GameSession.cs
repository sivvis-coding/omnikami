namespace SoraKami.Performance;

/// <summary>What the player wants for one game. Remembered between sessions.</summary>
/// <param name="Target">FPS, or null for no limit.</param>
/// <param name="Auto">Lower the limit when the game cannot hold it, and raise it back when it can.</param>
/// <param name="Driver">Driver options to use only while this game is open.</param>
/// <param name="Saving">Take away the watts that the game does not need to hold its limit.</param>
/// <param name="Free">They have asked for no limit. Without it, and without a target, the one that they have elsewhere stays.</param>
public sealed record GamePlan(int? Target = null, bool Auto = true, DriverState? Driver = null, bool Free = false, bool Saving = false)
{
    public GamePlan At(int? fps) => this with { Target = fps, Free = fps is null };

    public const int LowestTarget = 20, HighestTarget = 120;

    /// <summary>What is left of it when somebody else has changed these options of the driver.</summary>
    public GamePlan Without(DriverState theirs) =>
        Driver?.Where(of => of(theirs) is null) is { } left && left != Driver ? this with { Driver = left == new DriverState() ? null : left } : this;

    public GamePlan And(DriverState driver) => this with { Driver = driver.Or(Driver ?? new()) };
}

/// <param name="Cap">Limit in force right now, whoever has put it. Lower than the target if the game could not hold it. Null if there is none.</param>
/// <param name="Message">Last thing worth telling the player, or empty.</param>
/// <param name="Paused">The game draws nothing, so there is no telling how it runs now.</param>
/// <param name="Ours">The limit there is comes from the plan. If not, what the player chose here is not being done.</param>
/// <param name="Ignored">The driver has our limit, and the game goes well over it all the same.</param>
/// <param name="Screen">The last time that it was measured.</param>
/// <param name="Watts">Those that it has, when we are taking them away,</param>
/// <param name="Found">and whether they are the fewest.</param>
public sealed record LiveState(FrameStats Stats, GamePlan Plan, int? Cap, string Message, bool Ours = true, bool Paused = false, bool Ignored = false, ScreenMode Screen = ScreenMode.Unknown,
    int? Watts = null, bool Found = false)
{
    /// <summary>The most that the driver admits. It is how it is left without a limit, so it is not one.</summary>
    public const int NoCap = 1000;
    public static int? Real(int? cap) => cap < NoCap ? cap : null;
}

/// <summary>
/// One game, from opening to closing: applies the plan, watches the frames, moves the limit if needed,
/// and at the end puts the driver back and writes the session down.
/// </summary>
public sealed class GameSession
{
    private readonly string _game;
    private readonly DriverGuard? _driver;
    private readonly PowerGuard? _power;
    private (int Fps, int Watts)? _enough;
    private WattKeeper? _watts; // null while they are not ours
    private bool _measured; // somebody is looking at how it runs. Without that nobody would give the watts back
    private int _settled; // windows with the fewest watts and a limit lower than the chosen one
    private int _gone; // looks in a row with something else in front
    private readonly SessionLog _log;
    private readonly Func<Conditions> _conditions;
    private int _refreshHz;
    private readonly DateTimeOffset _start;
    public DateTimeOffset Began => _start;
    private readonly Lock _lock = new();
    private readonly FrameWindows _windows = new();
    private readonly List<((GamePlan, int?, Limiter, int, bool) With, FrameStats Stats)> _history = [];

    private GamePlan _plan;
    private GamePlan _still; // what of it was so, the last time that anybody looked
    private TargetKeeper _keeper;
    private Limiter _limiter;
    private Conditions? _machine; // the last time that anybody looked
    private int _again; // times that what had been measured has stopped counting
    private bool _scaled; // by the driver, whoever has asked for it
    private string _message = "";
    private string? _failed;
    private bool _begun, _back, _ended; // what the plan says nothing about has yet to go back
    private int _coming; // windows left in which the player has just come to the game
    private bool _insisted; // since they came
    private int _over; // windows in a row well over our limit
    private ScreenMode _screen;
    private bool _escapes;
    private int? _quiet; // looks since the last frame, once there has been one
    private GamePlan? _given; // the one whose limit was of another program when a new one was asked for

    /// <summary>Who puts the limit. Nobody, when the driver does not obey.</summary>
    private enum Limiter { Us, Another, Nobody }

    /// <summary>Raised after every window and every change, from whatever thread caused it.</summary>
    public event Action<LiveState>? Changed;
    public LiveState State { get; private set; }

    /// <param name="driver">Null when there is no AMD driver: it still measures and advises.</param>
    /// <param name="power">Null when the watts cannot be changed.</param>
    /// <param name="enough">The watts that were enough another day, and for which limit.</param>
    public GameSession(string game, GamePlan plan, DriverGuard? driver, SessionLog log, Func<Conditions> conditions, int refreshHz = 120, PowerGuard? power = null, (int Fps, int Watts)? enough = null)
    {
        (_power, _enough) = (power, enough);
        (_game, _plan, _still, _driver, _log, _conditions, _refreshHz, _start) = (game, plan, plan, driver, log, conditions, refreshHz, DateTimeOffset.Now);
        _keeper = new(plan.Target, refreshHz);
        State = new(FrameStats.Empty, plan, _keeper.Cap, "");
    }

    /// <summary>Applies the plan. Call it once the game is open. If the driver did not obey the last time, what was left behind goes back first.</summary>
    public void Start() => SetPlan(_plan, back: true);

    /// <param name="limit">The player has asked for this limit. If not, the one there is stays, although it has been lowered or is of another program.</param>
    /// <param name="back">What the plan says nothing about goes back to how the player had it.</param>
    public void SetPlan(GamePlan plan, bool limit = true, bool back = false)
    {
        lock (_lock)
        {
            if (_ended) return;
            bool same = !limit && plan.Target == _plan.Target && plan.Auto == _plan.Auto;
            if (!limit && plan == _plan) _again++; // it was not as the plan says, so neither is what was measured
            if (limit || !Insist()) NoticeOthers(); // nobody has looked since the panel is open
            bool theirs = _limiter == Limiter.Another, given = _given is { } old && old.Target == plan.Target;
            if (!same) _keeper = new(plan.Target, _refreshHz);
            if (!same && !back) _given = limit ? null : theirs ? _plan : given ? null : _given;
            // Going back is not asking for a limit: it is of whoever had it then, or has put it since.
            if (!same || _limiter == Limiter.Nobody) _limiter = (back || !limit && plan.Target is null) && (theirs || given) ? Limiter.Another : Limiter.Us;
            (_plan, _still, _message, _failed) = (plan, plan, "", null);
            _windows.Clear();
            _over = 0;
            _escapes &= same;
            Coming(); // the panel is in front, or the game has just been opened
            _back |= back;
            Apply(plan.Driver ?? new(), _back);
            try { _scaled = _driver?.Read().Rsr?.On ?? _scaled; }
            catch (DriverException) { } // the next look will tell
            Save(again: !same);
            Tell(same ? State.Stats : FrameStats.Empty); // what was measured with another limit says nothing about this one
        }
    }

    /// <summary>The charger has been plugged in or out, and this is what the player wants now. The machine may have put its own watts with it.</summary>
    /// <param name="enough">The watts that were enough the last time that it was so.</param>
    public void Turn(GamePlan plan, (int Fps, int Watts)? enough)
    {
        lock (_lock)
        {
            if (_ended) return;
            try { _power?.Restore(); }
            catch (Exception e) when (e is DriverException or IOException or UnauthorizedAccessException) { } // when the game is closed
            (_watts, _enough) = (null, enough);
            Coming(); // with the plug, other programs put their own too
            SetPlan(plan, limit: false);
        }
    }

    /// <summary>The game may have gone to another screen, where other limits are the smooth ones.</summary>
    public void OnScreen(int refreshHz)
    {
        lock (_lock)
        {
            if (_ended || refreshHz == _refreshHz) return;
            NoticeOthers(); // without permission to measure nobody else looks
            (_refreshHz, _keeper) = (refreshHz, new(_plan.Target, refreshHz));
            if (_plan.Target is not null && _limiter == Limiter.Us) Apply(new());
            Save(again: true);
        }
    }

    /// <summary>Feed every frame of the game.</summary>
    public void Add(Frame frame)
    {
        lock (_lock)
        {
            if (_ended) return;
            bool back = Paused;
            _quiet = 0;
            if (back) Tell(FrameStats.Empty); // it measures again
            if (_windows.Add(frame) is not { } window) return;
            var stats = FrameStats.From(window, _keeper.Cap);
            _screen = window.GroupBy(f => f.Screen).MaxBy(g => g.Count())!.Key;
            _message = "";
            if (Insist())
            {
                Tell(FrameStats.Empty); // it was measured without the limit
                return;
            }
            NoticeOthers();
            if (!_measured)
            {
                _measured = true;
                Save(again: true);
                _watts?.Again(); // this window was without them
            }
            if (_history.Count % PerMinute == 0) LookAtMachine();
            _history.Add((AsNow, stats));
            // With fewer watts it is not the game that falls short, so the limit does not go down until they are back.
            bool fair = _watts is not { Short: true } || _keeper.Cap is { } now && WattKeeper.Holds(stats, now);
            if (fair && _plan.Auto && _limiter == Limiter.Us && _driver is not null && _keeper.Observe(stats) is { Action: not KeeperAction.None } move)
            {
                _message = move.Reason;
                Apply(new());
                Save(again: true);
                _over = 0; // it was measured with the limit before
            }
            else if (_watts is not null && TakeAway(stats)) _over = 0;
            else _over = _limiter == Limiter.Us && _keeper.Cap is { } cap && stats.AvgFps > cap * WellOver ? _over + 1 : 0;
            Tell(stats);
        }
    }

    // --- the watts ---

    /// <param name="again">With another limit, what was enough is not known any more.</param>
    private void Save(bool again)
    {
        try
        {
            if (!_plan.Saving || !_measured || _power is null || _limiter != Limiter.Us || _keeper.Cap is not { } cap)
            {
                _watts = null;
                _power?.Restore();
                return;
            }
            if (_watts is not null && !again) return;
            _settled = 0;
            if (_watts is not null) _power.Restore();
            // With one more than what was enough: it is easier to take it away than to begin short.
            _watts = _power.Most is { } most ? new(_power.Least, most, _enough is { } e && e.Fps == cap ? e.Watts + 1 : null) : null;
            if (_watts is { Short: true } && !Lent && !_power.Write(_watts.Watts)) _watts = null;
        }
        catch (Exception e) when (e is DriverException or IOException or UnauthorizedAccessException) { LeaveWatts(e.Message); }
    }

    /// <returns>Whether what has been measured is explained by the watts, and not by the game.</returns>
    private bool TakeAway(FrameStats stats)
    {
        if (_limiter != Limiter.Us || _keeper.Cap is not { } cap) { Save(again: false); return false; }
        if (stats.AvgFps > cap * WellOver) return false; // it does not keep to the limit, so that it holds it says nothing
        if (_keeper.Rising && !_watts!.Found && WattKeeper.Holds(stats, cap)) return false; // with fewer the room would be gone before the limit goes up
        bool wasShort = _watts!.Short;
        if (!_watts.Observe(stats, cap))
        {
            // With so few watts nobody could tell that there is room for a higher limit, as in a lighter place.
            _settled = _watts is { Found: true, Short: true } && cap < _keeper.Chosen ? _settled + 1 : 0;
            if (_settled < WindowsToTryAgain) return wasShort && !WattKeeper.Holds(stats, cap);
            _watts.Anew();
        }
        _settled = 0;
        try
        {
            if (!_power!.Write(_watts.Watts)) LeaveWatts("Has cambiado de modo en Armoury Crate, así que dejo los vatios como los has puesto.");
        }
        catch (Exception e) when (e is DriverException or IOException or UnauthorizedAccessException) { LeaveWatts(e.Message); }
        return true;
    }

    private const int WindowsToTryAgain = 10 * PerMinute;

    /// <summary>Nobody measures any more, so nobody would see that the game falls short: all the watts go back until somebody does.</summary>
    public void Unmeasured()
    {
        lock (_lock)
        {
            if (_ended) return;
            (_enough, _measured) = (Enough ?? _enough, false);
            Save(again: true);
            State = State with { Watts = null, Found = false };
        }
    }

    private void LeaveWatts(string why)
    {
        (_watts, _message) = (null, why);
        try { _power?.Restore(); }
        catch (Exception e) when (e is DriverException or IOException or UnauthorizedAccessException) { } // when the game is closed
    }

    /// <summary>The fewest watts with which it holds that limit, once they are known.</summary>
    public (int Fps, int Watts)? Enough { get { lock (_lock) return _watts is { Found: true } w && _keeper.Cap is { } cap ? (cap, w.Watts) : null; } }

    /// <summary>The player is looking at something else: what was being measured is not play. Call it at every look for as long as they are.</summary>
    /// <param name="panel">It is SoraKami, over the game. They have not gone anywhere.</param>
    public void Away(bool panel = false)
    {
        lock (_lock)
        {
            if (_ended) return;
            _windows.Clear();
            Coming();
            if (panel) { Return(); return; }
            if (++_gone != LooksToLend || _watts is null) return;
            // What they have gone to may need them.
            try { _power?.Restore(); }
            catch (Exception e) when (e is DriverException or IOException or UnauthorizedAccessException) { } // when the game is closed
            State = State with { Watts = null, Found = false };
        }
    }

    /// <summary>The game is in front. Call it at every look too.</summary>
    public void Here() { lock (_lock) if (!_ended) Return(); }

    // A notice may take the front for a moment, and the watts are not worth moving for that.
    private const int LooksToLend = 2;
    /// <summary>All the watts are back until the player comes to the game again.</summary>
    private bool Lent => _gone >= LooksToLend;

    private void Return()
    {
        bool lent = Lent;
        _gone = 0;
        if (!lent || _watts is null) return;
        try
        {
            // With another mode picked meanwhile there are other watts to begin from.
            if (_power!.Most != _watts.Most) Save(again: true);
            else if (_watts.Short && !_power.Write(_watts.Watts)) _watts = null;
        }
        catch (Exception e) when (e is DriverException or IOException or UnauthorizedAccessException) { LeaveWatts(e.Message); }
        _watts?.Again();
        State = State with { Watts = _watts?.Watts, Found = _watts?.Found == true };
    }

    /// <summary>Call it every couple of seconds. After a few without a frame, what was measured is no longer how it runs now.</summary>
    public void Look()
    {
        lock (_lock)
        {
            if (_ended || _quiet is not { } looks) return;
            _quiet = looks + 1;
            if (_quiet != LooksToPause) return;
            _windows.Clear();
            Tell(FrameStats.Empty);
        }
    }
    // A limit is never exact, and it may take a moment to be noticed: one window over it is nothing.
    private const double WellOver = 1.15;
    private const int WindowsToTell = 2;

    private const int LooksToPause = 3;
    private bool Paused => _quiet >= LooksToPause;

    private void Coming() => (_coming, _insisted) = (2, false);

    /// <summary>How it goes now. What was measured with another plan or another limit says less about this one, but more than a few seconds.</summary>
    public FrameStats Going => WithThis is { Seconds: >= 60 } enough ? enough : Overall;

    /// <summary>Everything measured so far, as one.</summary>
    public FrameStats Overall { get { lock (_lock) return FrameStats.Combine([.. _history.Select(w => w.Stats)]); } }

    /// <summary>What has been measured with the plan and the limit that there are now, as one.</summary>
    public FrameStats WithThis { get { lock (_lock) return FrameStats.Combine([.. Alike]); } }

    /// <summary>
    /// The same, minute by minute. Null if there would be no telling why it runs as it does: nobody knows how the machine is, the limit
    /// is not ours or is about to go up, or somebody else has changed what the plan says of the driver.
    /// </summary>
    public Stretch? Lately()
    {
        lock (_lock)
        {
            LookAtMachine();
            if (_machine is not { } now || _limiter != Limiter.Us || _keeper.Rising || _still != _plan || _watts is not null) return null;
            return new([.. Alike.Chunk(PerMinute).Where(m => m.Length == PerMinute).Select(FrameStats.Combine)], _plan.Target, _keeper.Cap, now);
        }
    }
    private const int PerMinute = 60 / FrameWindows.Seconds;

    // The limit may go down and up again, and a change be taken back: what was measured before that counts again.
    private (GamePlan, int?, Limiter, int, bool) AsNow => (_still, _keeper.Cap, _limiter, _again, _scaled);
    private IEnumerable<FrameStats> Alike => _history.Where(w => w.With == AsNow).Select(w => w.Stats);

    // Without the charger it is another machine, so what was measured with it stops counting. And so does what is measured while somebody
    // else has changed what the plan says of the driver. Once a minute, because it takes a while.
    private void LookAtMachine()
    {
        try
        {
            var now = _conditions();
            if (_machine is { } then)
            {
                if (Diagnosis.Apart(now, then) is not null) _again++;
                now = now with { Driver = now.Driver.Or(then.Driver) }; // what the driver does not let us read is as it was, as far as we know
            }
            (_machine, _scaled) = (now, now.Driver.Scales);
            if (_driver is not null) _still = _plan.Without(_driver.Theirs(now.Driver));
        }
        catch (DriverException) { } // as far as we know, it is as it was
    }

    /// <summary>In a window it has gone well over the limit there is. Once seen it stays: near the edge it would come and go.</summary>
    public bool Escapes { get { lock (_lock) return _escapes; } }

    /// <summary>The limit is ours.</summary>
    public bool Limits { get { lock (_lock) return _limiter == Limiter.Us; } }

    /// <summary>Why the driver is not as the plan says, or null.</summary>
    public string? Failed { get { lock (_lock) return _failed; } }

    /// <summary>Average FPS of the last windows, oldest first.</summary>
    public IReadOnlyList<double> Recent(int count) { lock (_lock) return [.. _history.TakeLast(count).Select(w => w.Stats.AvgFps)]; }

    public Session Snapshot()
    {
        lock (_lock)
        {
            var all = Overall;
            return new(_game, _start, all.Seconds / 60, _plan.Target, State.Cap, all, _conditions() with { Watts = _watts?.Watts });
        }
    }

    /// <summary>Puts the driver back and saves the session if it was long enough to mean something.</summary>
    public void End()
    {
        lock (_lock)
        {
            if (_ended) return;
            _ended = true;
            try
            {
                var session = Snapshot(); // before restoring: the driver state is part of it
                if (session.Minutes >= 2) _log.Add(session);
            }
            finally
            {
                try { _power?.Restore(); }
                finally { _driver?.Restore(); }
            }
        }
    }

    private Setting? CapFor(int? fps)
    {
        if (fps is { } f) return new(true, f);
        // "No limit" also means lifting a limit that was already there.
        return _driver?.ReadCap() is { } now ? now with { On = false } : null;
    }

    // Some programs have a profile for each game, and with it they put back the limit there was as soon as the game is in front. Nobody has
    // chosen that, so ours goes in again, once each time that the player comes to the game. If it does not stay, it is of whoever insists.
    private bool Insist()
    {
        if (_coming == 0) return false;
        _coming--;
        if (_driver is null || _limiter != Limiter.Us || _insisted) return false;
        try
        {
            var cap = _driver.ReadCap();
            if (_driver.Theirs(new(Cap: cap)).Cap is null || !_driver.IsUndone(cap)) return false;
        }
        catch (Exception e) when (e is DriverException or IOException or UnauthorizedAccessException) { return false; }
        (_insisted, _message) = (true, $"Otro programa había quitado {(_keeper.Cap is { } ours ? $"el límite de {ours}" : "lo de ir sin límite")} al volver al juego. Lo he puesto otra vez.");
        Apply(new());
        return true;
    }

    // Two programs setting the same limit would fight for ever. The other one wins, and the player is told.
    private void NoticeOthers()
    {
        if (_driver is null || _limiter == Limiter.Another) return;
        try
        {
            if (_driver.Theirs(new(Cap: _driver.ReadCap())).Cap is null) return;
            _limiter = Limiter.Another;
            _driver.Write(new()); // from now on it is not ours, even if they end up with the same
        }
        catch (Exception e) when (e is DriverException or IOException or UnauthorizedAccessException) { }
    }

    /// <summary>These options, and the limit while it is ours.</summary>
    private void Apply(DriverState options, bool back = false)
    {
        try
        {
            if (back && (_back = _driver?.Restore() == false)) _message = _failed = "El driver no me deja leer uno de sus ajustes. Lo intentaré otra vez al cerrar el juego.";
            if ((back || !_begun) && _plan is { Target: null, Free: false } && !_back && _driver?.ReadCap() is { On: true }) _limiter = Limiter.Another; // nobody has asked for it to go
            _begun = true;
            _driver?.Write(_limiter == Limiter.Us ? options with { Cap = CapFor(_keeper.Cap) } : options);
        }
        catch (DriverException e) { GiveUp(e.Message); }
        // The way back could not be written down, so nothing was changed.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GiveUp("No puedo guardar cómo estaba el driver, así que no lo toco. Mira si el disco está lleno."); }

        void GiveUp(string why) => (_message, _failed, _limiter) = (why, why, Limiter.Nobody);
    }

    private void Tell(FrameStats stats)
    {
        // For as long as the limit is not ours, that is what there is to tell.
        var why = _limiter switch
        {
            Limiter.Another when _plan is { Target: null, Free: false } => Theirs() is null ? "" : "Ya tenías puesto un límite de FPS fuera de SoraKami y lo respeto. Si quieres otro, o ninguno, elígelo aquí.",
            Limiter.Another => "Otro programa ha cambiado el límite de FPS, quizá AMD Software o Armoury Crate. Dejo de ajustarlo. " + (_plan.Target is null ? "Si lo quieres de vuelta, elige los FPS otra vez." : "Si lo quieres de vuelta, pulsa «Volver a ponerlo» en la pestaña de los FPS."),
            Limiter.Nobody => _failed!,
            _ => "",
        };
        State = new(stats, _plan, _limiter == Limiter.Us ? _keeper.Cap : Theirs(), _message.Length > 0 ? _message : why, _limiter == Limiter.Us, Paused, _limiter == Limiter.Us && _over >= WindowsToTell, _screen, Lent ? null : _watts?.Watts, !Lent && _watts?.Found == true);
        _escapes = _screen != ScreenMode.Exclusive && (_escapes || State is { Ignored: true, Screen: ScreenMode.Window });
        Changed?.Invoke(State);

        int? Theirs()
        {
            try { return _driver?.ReadCap() is { On: true } cap ? LiveState.Real(cap.Value) : null; }
            catch (DriverException) { return null; }
        }
    }
}
