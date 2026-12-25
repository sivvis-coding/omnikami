using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Windows;

namespace SoraKami.App.Models;

public sealed class GameTile(KnownGame game, bool open, Pictures pictures)
{
    public KnownGame Game => game;
    public bool Open => open;
    public string Name => Game.Profile.Name;
    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "";
    /// <summary>Not looked for until the tile is on the screen. Null for games that have none: then the initial stays.</summary>
    public Task<Bitmap?> Picture => field ??= pictures.Of(game);
    public string State => Game.Profile.Tailored ? "Con ficha propia" : "";
}

public sealed record ProgramTile(Program Program)
{
    public string Name => Path.GetFileNameWithoutExtension(GameWatcher.FileName(Program.Path));
    public string Where => Program.Path;
}

public sealed partial class LibraryModel(GameHub hub, Pictures pictures, Action<KnownGame> open, Action openReports, Action<Action> onScreen) : ObservableObject
{
    public UpdateModel Update => field ??= new(hub, onScreen, fresh => { hub.Handheld.GiveWayTo(fresh); Quit(); });
    public string VersionText => $"SoraKami {Facts.Version}";
    [ObservableProperty] public partial IReadOnlyList<GameTile> Games { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ProgramTile> Programs { get; private set; } = [];
    [ObservableProperty] public partial bool Choosing { get; private set; }
    [ObservableProperty] public partial string Problems { get; private set; } = "";
    /// <summary>Says how many there are, or nothing if there are none.</summary>
    [ObservableProperty] public partial string ReportsText { get; private set; } = "";
    [RelayCommand] private void OpenReports() => openReports();

    public void Refresh()
    {
        ReportsText = hub.Reports.Pending().Count is > 0 and var noted ? $"Fallos apuntados: {noted}" : "";
        Games = [.. hub.Games.Select(g => (Game: g, Open: hub.Active?.Profile.Id == g.Profile.Id)).Where(g => g.Open || hub.IsInstalled(g.Game)).Select(g => new GameTile(g.Game, g.Open, pictures))
            .OrderByDescending(t => t.Open).ThenByDescending(t => t.Game.Profile.Tailored).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];
        Problems = hub.Errors.Count > 0 ? $"La ficha «{hub.Errors[0].Game}» tiene un error en {hub.Errors[0].File}, así que no la uso. La orden check-game dice cómo arreglarlo." : "";
    }

    [RelayCommand] private void Open(GameTile tile) => open(tile.Game);

    [RelayCommand]
    private void Choose()
    {
        Choosing = !Choosing;
        if (Choosing)
            Programs = [.. hub.Handheld.Programs().Where(p => p.HasWindow && p.Id != Environment.ProcessId).OrderByDescending(p => p.Memory).Take(12).Select(p => new ProgramTile(p))];
    }

    [RelayCommand]
    private void Add(ProgramTile tile)
    {
        var game = hub.Add(tile.Program);
        Choosing = false;
        Refresh();
        open(game);
    }

    /// <summary>Asking Windows takes a moment: not until it is on the screen.</summary>
    public bool Starts => _starts ??= hub.Handheld.OpensWithWindows();
    private bool? _starts;
    public string StartText => $"Arrancar con Windows: {(Starts ? "sí" : "no")}";
    /// <summary>There is something else to do, and only the player can.</summary>
    public bool StartsLate => Starts && hub.Handheld.HasXboxMode;
    [RelayCommand]
    private async Task ToggleStart()
    {
        bool on = !Starts;
        Problems = "";
        try
        {
            await hub.Handheld.OpenWithWindows(on);
            _starts = null;
            if (!on && Starts) Problems = "Windows no ha dado permiso, así que SoraKami seguirá arrancando solo. Prueba otra vez.";
            else if (StartsLate) Problems = "Si tu consola enciende en el modo Xbox, falta un paso: Windows no abre nada hasta que entras en el escritorio. Pulsa «Arrancar también en el modo Xbox».";
        }
        catch (Exception e) when (Trouble.Expected(e)) { _starts = null; Problems = Trouble.Text(e); }
        SayStart();
    }
    private void SayStart() { foreach (var what in new[] { nameof(StartText), nameof(Starts), nameof(StartsLate) }) OnPropertyChanged(what); }

    public string CallText => TextOf(CallFor.Open, "Llamarme jugando");
    public string TalkText => TextOf(CallFor.Talk, "Hablarme jugando");
    public bool CanForgetTalk => hub.Calls.Talk is not null;
    /// <summary>What the player presses now is to choose it, and does nothing else.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LearnsOpen), nameof(LearnsTalk), nameof(CallText), nameof(TalkText))] public partial CallFor? Learning { get; private set; }
    public bool LearnsOpen => Learning == CallFor.Open;
    public bool LearnsTalk => Learning == CallFor.Talk;
    /// <inheritdoc cref="Summon.Learn"/>
    internal Action<Action<Call, Chosen>?> Learn { get; set; } = _ => { };
    internal TimeSpan LearnFor { get; set; } = TimeSpan.FromSeconds(15);
    private int _lessons;

    private string TextOf(CallFor what, string name) => Learning == what ? "Escuchando…" : $"{name}: {(hub.Calls[what] is { } call ? CallNames.Of(call) : "sin botón")}";
    private void SayCalls() { foreach (var what in new[] { nameof(CallText), nameof(TalkText), nameof(CanForgetTalk) }) OnPropertyChanged(what); }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ChangeCall(CallFor what)
    {
        if (Learning is not null) { StopLearning(); return; }
        int mine = ++_lessons;
        Learning = what;
        Problems = $"{(what == CallFor.Talk ? "Con esto abriré el panel ya escuchándote. " : "")}Mantén a la vez los botones del mando que quieras, o pulsa el botón de atrás si en Armoury Crate le has puesto una tecla. Si no pulsas nada en {LearnFor.TotalSeconds:0} segundos, se queda como estaba.";
        Learn((call, how) => onScreen(() => { if (mine == _lessons && Learning == what) Learned(what, call, how); }));
        await Task.Delay(LearnFor);
        if (mine == _lessons) StopLearning();
    }

    internal void StopLearning()
    {
        if (Learning is null) return;
        Learn(null);
        (Learning, Problems) = (null, "");
    }

    [RelayCommand] private void ForgetTalk() => Keep(hub.Calls.With(CallFor.Talk, null), "Quitado: ya no hay ningún botón que abra el micrófono.");

    private void Learned(CallFor what, Call call, Chosen how)
    {
        Learning = null;
        var (name, calls) = (CallNames.Of(call), hub.Calls.With(what, call));
        if (how == Chosen.OfTheGames) Problems = $"{name} es de los juegos. Elige una tecla de las F, como F9, o una combinación con Ctrl o Alt.";
        else if (how == Chosen.Taken) Problems = $"{name} ya lo usa otro programa. Prueba con otra tecla.";
        else if (calls.Clash) Problems = $"{name} se pisa con {CallNames.Of(call == Call.Always ? call : hub.Calls[what == CallFor.Open ? CallFor.Talk : CallFor.Open]!)}, que es para {(what == CallFor.Open ? "hablarme" : "abrirme")}. Elige otra cosa.";
        else Keep(calls, (call.Buttons & (Call.View | Call.Menu)) == (Call.View | Call.Menu) && hub.Handheld.HasXboxMode
            ? $"Guardado: {name}. Pero en el modo Xbox, Vista + Menú también hace de botón Xbox para el juego, y puede abrirse Steam a la vez que yo."
            : $"Guardado: {(call.Key == 0 ? "mantén" : "pulsa")} {name} y {(what == CallFor.Talk ? "te escucho" : "vendré")}.");
    }

    private void Keep(Calls calls, string said)
    {
        try { hub.Calls = calls; Problems = said; }
        catch (Exception e) when (Trouble.Expected(e)) { Problems = Trouble.Text(e); }
        SayCalls();
    }

    [RelayCommand]
    private async Task StartInXboxMode()
    {
        try
        {
            await hub.Handheld.OpenWithWindows(true); // one that starts as v0.1.14 did is not on that list
            hub.Handheld.ShowStartupList();
            Problems = "En la lista que se ha abierto, busca SoraKami y elige que se abra al iniciar sesión (en inglés, «Start at log in»). Después, reinicia la consola.";
        }
        catch (Exception e) when (Trouble.Expected(e)) { Problems = Trouble.Text(e); }
        _starts = null;
        SayStart();
    }

    /// <summary>Says when Windows opened it, or nothing if it was the player. Without it nobody could tell whether it works in Xbox mode, which has no clock to look by.</summary>
    [ObservableProperty] public partial string AloneText { get; private set; } = "";
    public void OpenedAlone(DateTime when) => AloneText = $"Windows ha abierto SoraKami a las {when:HH:mm}{(hub.Handheld.InXboxMode ? ", en el modo Xbox" : "")}.";

    public event Action? QuitAsked;
    [RelayCommand] private void Quit() => QuitAsked?.Invoke();

    public void StopChoosing() => Choosing = false;
}

public sealed partial class GameModel : ObservableObject
{
    public KnownGame Game { get; }
    public string Name => Game.Profile.Name;
    private readonly GameHub _hub;
    private readonly Action<string> _say;
    /// <summary>It is closed, and it is known how to open it.</summary>
    public bool CanPlay => _hub.IsInstalled(Game) && _hub.SessionOf(Game) is null;
    internal void Look() => OnPropertyChanged(nameof(CanPlay));

    [RelayCommand]
    public void Play()
    {
        if (!CanPlay) return;
        if (Mods.Busy) { _say("Espera a que acabe con el mod y vuelve a pulsar."); return; } // its files are still being put
        try
        {
            _hub.Play(Game);
            _say($"Abriendo {Name}… Para llamarme mientras juegas, {(_hub.Calls.Open.Key == 0 ? "mantén" : "pulsa")} {CallNames.Of(_hub.Calls.Open)}.");
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
    }

    public PerformanceModel Performance { get; }
    public ModsModel Mods { get; }
    public TrophiesModel Trophies { get; }
    [ObservableProperty] public partial Bitmap? Picture { get; private set; }
    [ObservableProperty] public partial int Tab { get; set; }

    public GameModel(GameHub hub, KnownGame game, Action<string> say, Pictures? pictures = null, ListenModel? voice = null)
    {
        (Game, _hub, _say) = (game, hub, say);
        if (pictures is not null) _ = Ask(pictures);
        Performance = new(hub, game, say, () => { Mods!.Nexus.Close(); Tab = 1; });
        Mods = new(hub, game, say, Performance.Refresh, voice);
        Trophies = new(hub, game, say);
    }

    private async Task Ask(Pictures pictures) => Picture = await pictures.Of(Game);

    partial void OnTabChanged(int value)
    {
        if (value == 0) Performance.Refresh();
        if (value == 1) _ = Mods.Refresh();
        if (value == 2) _ = Trophies.Load();
    }

    public void MoveTab(int by) => Tab = (Tab + by + 3) % 3;
}

public sealed partial class MainModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly ListenModel _voice;
    private readonly Pictures _pictures;
    private bool _played, _noted; // a game has been open since the list came out, and something was noted
    private ReportsModel? _reports;
    private readonly List<GameModel> _pages = [];

    public LibraryModel Library { get; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(InGame), nameof(InLibrary), nameof(CanGoBack))] public partial ObservableObject Screen { get; private set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanGoBack))] public partial string Toast { get; private set; } = "";
    public bool InGame => Screen is GameModel;
    public bool InLibrary => Screen == Library;
    /// <summary>What B does now: stops what is going on, closes the message or goes back. Null when there is nowhere to go back to.</summary>
    private Action? Way => Screen is ReportsModel { Doing: not (Doing.Nothing or Doing.Sending) } busy ? busy.Stop : Screen is GameModel { Mods.Hearing: true } ? () => _voice.GiveUp() : Toast.Length > 0 ? CloseToast : Screen switch
    {
        GameModel { Tab: 1, Mods.Nexus: { IsOpen: true } nexus } => nexus.Back,
        LibraryModel l => l.Choosing ? l.StopChoosing : null,
        _ => ToLibrary,
    };
    public bool CanGoBack => Way is not null;

    /// <summary>There is something to look at, whether the window is there or not.</summary>
    public event Action? Wanted;

    /// <param name="onScreen">Runs something on the thread of the screen: the hub speaks from others.</param>
    public MainModel(GameHub hub, ListenModel voice, Action<Action> onScreen)
    {
        (_hub, _voice, _pictures) = (hub, voice, new(hub));
        Library = new(hub, _pictures, Open, ToReports, onScreen);
        Library.Refresh();
        Library.PropertyChanged += (_, c) => { if (c.PropertyName == nameof(LibraryModel.Choosing)) OnPropertyChanged(nameof(CanGoBack)); };
        Screen = Library;
        hub.ActiveChanged += () => onScreen(ActiveChanged);
        hub.GamesChanged += () => onScreen(() => { if (Shown) Library.Refresh(); });
        hub.Live += s => onScreen(() => { if (Shown && Screen is GameModel g && g.Game.Profile.Id == _hub.Active?.Profile.Id) g.Performance.Show(s); });
        hub.Marked += id => onScreen(() => { if (Screen is GameModel g && g.Game.Profile.Id == id) g.Trophies.CatchUp(); });
        hub.Message += m =>
        {
            var of = hub.Active?.Profile.Id; // now, because by the time that it is on the screen it may be another
            onScreen(() => { Say(m); _toast = (of, true); });
        };
        hub.Over += m => onScreen(() => { if (Toast == m) Toast = ""; });
        hub.Noted += () => onScreen(() =>
        {
            _noted = _played |= hub.Active is not null;
            if (hub.Active is null) ActiveChanged(); // the game may have closed while it was being told
            else if (Shown && Screen == Library) Library.Refresh();
            (Screen as ReportsModel)?.Refresh();
        });
    }

    /// <summary>Hidden by the clock it does nothing: a game that is starting needs the machine for itself.</summary>
    public bool Shown
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (value) ActiveChanged();
        }
    } = true;

    public void Say(string message) { (Toast, _toast) = (message, default); _hub.Remember(message); }
    private (string? Game, bool FromHub) _toast; // whose the message is, and whether it came by itself

    /// <summary>A message is about what was on the screen, so it goes with it. If nobody has asked to leave, what they may not have read yet stays, unless it is of another game.</summary>
    private void Clear(string? next = null, bool asked = true)
    {
        if (asked || !_toast.FromHub || _toast.Game is { } of && of != next) Toast = "";
    }
    [RelayCommand] private void CloseToast() => Toast = "";

    private void Open(KnownGame game) => Open(game, asked: true);
    private void Open(KnownGame game, bool asked)
    {
        Clear(game.Profile.Id, asked);
        // The page that is still putting a mod is the one that knows it. Another would offer to play, or to take it out.
        _pages.RemoveAll(p => !p.Mods.Busy);
        if (_pages.Find(p => p.Game.Profile.Id == game.Profile.Id) is not { } model)
        {
            GameModel? page = null;
            // One that is still at something may have something to say when another is on the screen.
            _pages.Add(model = page = new GameModel(_hub, game, m => Say(page is null || Screen == page || _opening == page ? m : $"{page.Name}: {m}"), _pictures, _voice));
            model.Mods.Landed += () => { if (Screen == model) Wanted?.Invoke(); };
            model.Mods.Echo += m => (Toast, _toast) = (m, default);
        }
        _opening = model;
        Screen = model;
        _opening = null;
    }
    private GameModel? _opening;

    private void ActiveChanged()
    {
        _played |= _hub.Active is not null;
        // What was noted while playing is looked at now, when there is time for it.
        if (_hub.Active is null && _noted)
        {
            ToReports();
            _noted = _played = false;
            Wanted?.Invoke();
            return;
        }
        if (!Shown) return;
        Library.Refresh();
        if (_hub.Active is null) _ = Library.Update.Look();
        // Opening a game takes you to it; closing it leaves you there, to read how it went.
        if (_hub.Active is { } active && (Screen as GameModel)?.Game.Profile.Id != active.Profile.Id) Open(active, asked: false);
        else if (Screen is GameModel g) 
        {
            g.Performance.Refresh();
            g.Look();
            if (g.Tab == 2) _ = g.Trophies.Load(); // there may be new ones
        }
    }

    /// <returns>False if there is nowhere to go back to.</returns>
    public bool Back()
    {
        var way = Way;
        way?.Invoke();
        return way is not null;
    }

    [RelayCommand] private void ToLibrary() { Clear(); Library.Refresh(); Screen = Library; }
    /// <summary>The arrow at the top of a game. Unlike B, it does not stop at the message.</summary>
    [RelayCommand] private void Leave() { if (Screen is GameModel { Tab: 1, Mods.Nexus: { IsOpen: true } nexus }) nexus.Back(); else ToLibrary(); }
    private void ToReports()
    {
        Clear(asked: !_noted); // with something noted, it is the game that has closed
        // A new one would not know what this one is still sending or being told.
        if (_reports is not { Doing: Doing.Sending or Doing.Talking })
        {
            _reports = new(_hub, _voice, Say);
            _reports.PropertyChanged += (_, c) => { if (c.PropertyName == nameof(ReportsModel.Doing)) OnPropertyChanged(nameof(CanGoBack)); };
        }
        Screen = _reports;
    }
    partial void OnScreenChanging(ObservableObject value)
    {
        Away();
        (Screen as GameModel)?.Mods.StopWaiting();
    }

    /// <summary>What X does: opens the game of this page, or the one that is chosen in the list.</summary>
    public void Play(GameTile? chosen)
    {
        if (Screen is GameModel { Mods.Hearing: false } here) here.Play();
        else if (Screen == Library && chosen is not null) { Open(chosen.Game); ((GameModel)Screen).Play(); }
    }

    /// <summary>What Y does.</summary>
    public void Talk() => (Screen switch { ReportsModel r => r.SayAgainCommand, GameModel { Tab: 1 } g => g.Mods.AskCommand, _ => null })?.Execute(null);
    /// <summary>Another window is in front.</summary>
    public void Away()
    {
        Library.StopLearning();
        if (!(Screen is ReportsModel { IsTalking: true } || Screen is GameModel game && game.Mods.StopHearing())) return;
        if (_voice.Open) _voice.GiveUp(); // half a sentence must not take the place of a whole one
        _voice.Leave();
    }

    /// <returns>False if there are no tabs here.</returns>
    public bool MoveTab(int by)
    {
        if (Screen is not GameModel { Mods.Hearing: false } game) return false;
        game.MoveTab(by);
        return true;
    }
}
