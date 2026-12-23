namespace OmniKami.Performance;

/// <summary>What the player wants for one game. Remembered between sessions.</summary>
/// <param name="Target">FPS, or null for no limit.</param>
/// <param name="Auto">Lower the limit when the game cannot hold it, and raise it back when it can.</param>
/// <param name="Driver">Driver options to use only while this game is open.</param>
public sealed record GamePlan(int? Target = null, bool Auto = true, DriverState? Driver = null)
{
    public const int LowestTarget = 20, HighestTarget = 120;
}

/// <param name="Cap">Limit in force right now. Lower than the target if the game could not hold it.</param>
/// <param name="Message">Last thing worth telling the player, or empty.</param>
public sealed record LiveState(FrameStats Stats, GamePlan Plan, int? Cap, string Message);

/// <summary>
/// One game, from opening to closing: applies the plan, watches the frames, moves the limit if needed,
/// and at the end puts the driver back and writes the session down.
/// </summary>
public sealed class GameSession
{
    private readonly string _game;
    private readonly DriverGuard? _driver;
    private readonly SessionLog _log;
    private readonly Func<Conditions> _conditions;
    private readonly int _refreshHz;
    private readonly DateTimeOffset _start;
    private readonly Lock _lock = new();
    private readonly FrameWindows _windows = new();
    private readonly List<FrameStats> _history = [];
    private int _before; // how many of them are from another plan

    private GamePlan _plan;
    private TargetKeeper _keeper;
    private string _message = "";
    private bool _handsOff, _ended;

    /// <summary>Raised after every window and every change, from whatever thread caused it.</summary>
    public event Action<LiveState>? Changed;
    public LiveState State { get; private set; }

    /// <param name="driver">Null when there is no AMD driver: it still measures and advises.</param>
    public GameSession(string game, GamePlan plan, DriverGuard? driver, SessionLog log, Func<Conditions> conditions, int refreshHz = 120)
    {
        (_game, _plan, _driver, _log, _conditions, _refreshHz, _start) = (game, plan, driver, log, conditions, refreshHz, DateTimeOffset.Now);
        _keeper = new(plan.Target, refreshHz);
        State = new(FrameStats.Empty, plan, _keeper.Cap, "");
    }

    /// <summary>Applies the plan. Call it once the game is open.</summary>
    public void Start() => SetPlan(_plan);

    public void SetPlan(GamePlan plan)
    {
        lock (_lock)
        {
            if (_ended) return;
            // Turning on a driver option is no reason to forget what the game can hold.
            bool sameLimit = plan.Driver != _plan.Driver && plan.Target == _plan.Target && plan.Auto == _plan.Auto && !_handsOff;
            if (plan != _plan) _before = _history.Count;
            _plan = plan;
            if (!sameLimit) _keeper = new(plan.Target, _refreshHz);
            _handsOff = false;
            _message = "";
            _windows.Clear();
            Apply((plan.Driver ?? new()) with { Cap = CapFor(_keeper.Cap) });
            Tell(sameLimit ? State.Stats : FrameStats.Empty); // what was measured with another limit says nothing about this one
        }
    }

    /// <summary>Feed every frame of the game.</summary>
    public void Add(Frame frame)
    {
        lock (_lock)
        {
            if (_ended || _windows.Add(frame) is not { } window) return;
            var stats = FrameStats.From(window, _keeper.Cap);
            _history.Add(stats);
            _message = "";
            NoticeOthers();
            if (_plan.Auto && !_handsOff && _driver is not null && _keeper.Observe(stats) is { Action: not KeeperAction.None } move)
            {
                _message = move.Reason;
                Apply(new(Cap: CapFor(move.Cap)));
            }
            Tell(stats);
        }
    }

    /// <summary>The player is looking at something else: what was being measured is not play.</summary>
    public void Away() { lock (_lock) _windows.Clear(); }

    /// <summary>Everything measured so far, as one.</summary>
    public FrameStats Overall { get { lock (_lock) return FrameStats.Combine(_history); } }

    /// <summary>What has been measured since the plan last changed, as one.</summary>
    public FrameStats WithThisPlan { get { lock (_lock) return FrameStats.Combine([.. _history.Skip(_before)]); } }

    /// <summary>Average FPS of the last windows, oldest first.</summary>
    public IReadOnlyList<double> Recent(int count) { lock (_lock) return [.. _history.TakeLast(count).Select(s => s.AvgFps)]; }

    public Session Snapshot()
    {
        lock (_lock)
        {
            var all = FrameStats.Combine(_history);
            return new(_game, _start, all.Seconds / 60, _plan.Target, _keeper.Cap, all, _conditions());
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
            finally { _driver?.Restore(); }
        }
    }

    private Setting? CapFor(int? fps)
    {
        if (fps is { } f) return new(true, f);
        // "No limit" also means lifting a limit that was already there.
        return _driver?.ReadCap() is { } now ? now with { On = false } : null;
    }

    // Two programs setting the same limit would fight for ever. The other one wins, and the player is told.
    private void NoticeOthers()
    {
        if (_driver is null || _handsOff) return;
        try
        {
            if (_driver.ReadCap() is not { } now) return;
            var ours = _keeper.Cap is { } fps ? new Setting(true, fps) : now with { On = false };
            if (now.SameEffect(ours)) return;
            _handsOff = true;
            _message = "Otro programa ha cambiado el límite de FPS, quizá Armoury Crate. Dejo de ajustarlo. Si lo quieres de vuelta, elige los FPS otra vez.";
        }
        catch (DriverException) { }
    }

    private void Apply(DriverState wanted)
    {
        try { _driver?.Write(wanted); }
        catch (DriverException e) { (_message, _handsOff) = (e.Message, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The way back could not be written down, so nothing was changed.
            (_message, _handsOff) = ("No puedo guardar cómo estaba el driver, así que no lo toco. Mira si el disco está lleno.", true);
        }
    }

    private void Tell(FrameStats stats)
    {
        State = new(stats, _plan, _keeper.Cap, _message);
        Changed?.Invoke(State);
    }
}
