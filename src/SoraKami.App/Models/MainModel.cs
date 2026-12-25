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

public sealed partial class LibraryModel(GameHub hub, Pictures pictures, Action<KnownGame> open, Action quit, Action<Action> onScreen) : ObservableObject
{
    public UpdateModel Update => field ??= new(hub, onScreen, fresh => { hub.Handheld.GiveWayTo(fresh); quit(); });
    [ObservableProperty] public partial IReadOnlyList<GameTile> Games { get; private set; } = [];
    [ObservableProperty] public partial string Problems { get; private set; } = "";

    /// <summary>What waits in the settings, or nothing.</summary>
    [ObservableProperty] public partial string Waiting { get; private set; } = "";

    public void Refresh()
    {
        Waiting = hub.Reports.Pending().Count switch { 0 => "", 1 => "1 fallo apuntado", var noted => $"{noted} fallos apuntados" };
        Games = [.. hub.Games.Select(g => (Game: g, Open: hub.Active?.Profile.Id == g.Profile.Id)).Where(g => g.Open || hub.IsInstalled(g.Game)).Select(g => new GameTile(g.Game, g.Open, pictures))
            .OrderByDescending(t => t.Open).ThenByDescending(t => t.Game.Profile.Tailored).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];
        Problems = hub.Errors.Count > 0 ? $"La ficha «{hub.Errors[0].Game}» tiene un error en {hub.Errors[0].File}, así que no la uso. La orden check-game dice cómo arreglarlo." : "";
    }

    [RelayCommand] private void Open(GameTile tile) => open(tile.Game);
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
    public SettingsModel Settings { get; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(InGame), nameof(InLibrary), nameof(CanGoBack))] public partial ObservableObject Screen { get; private set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanGoBack))] public partial string Toast { get; private set; } = "";
    public bool InGame => Screen is GameModel;
    public bool InLibrary => Screen == Library;
    /// <summary>What B does now: stops what is going on, closes the message or goes back. Null when there is nowhere to go back to.</summary>
    private Action? Way => Screen is ReportsModel { Doing: not (Doing.Nothing or Doing.Sending) } busy ? busy.Stop : Screen is GameModel { Mods.Hearing: true } ? () => _voice.GiveUp() : Toast.Length > 0 ? CloseToast : Screen switch
    {
        GameModel { Tab: 1, Mods.Nexus: { IsOpen: true } nexus } => nexus.Back,
        LibraryModel => null,
        SettingsModel { Choosing: true } settings => settings.StopChoosing,
        SettingsModel { AsksAge: true } settings => () => settings.LeaveAgeCommand.Execute(null),
        _ => GoUp,
    };
    public bool CanGoBack => Way is not null;

    /// <summary>There is something to look at, whether the window is there or not.</summary>
    public event Action? Wanted;

    /// <param name="onScreen">Runs something on the thread of the screen: the hub speaks from others.</param>
    public MainModel(GameHub hub, ListenModel voice, Action<Action> onScreen)
    {
        (_hub, _voice, _pictures) = (hub, voice, new(hub));
        Settings = new(hub, Open, () => { ToReports(); _fromSettings = true; }, onScreen);
        Library = new(hub, _pictures, Open, Settings.Quit, onScreen);
        Library.Refresh();
        Screen = Library;
        hub.ActiveChanged += () => onScreen(ActiveChanged);
        hub.GamesChanged += () => onScreen(() => { if (Shown) Library.Refresh(); });
        hub.Live += s => onScreen(() => { if (Shown && Screen is GameModel g && g.Game.Profile.Id == _hub.Active?.Profile.Id) g.Performance.Show(s); });
        hub.PlanChanged += id => onScreen(() => { if (Shown && Screen is GameModel g && g.Game.Profile.Id == id) g.Performance.CatchUp(); });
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
            (Screen as SettingsModel)?.Refresh();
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
        // The page that is still putting a mod, or bringing it, is the one that knows it. Another would offer to play, or to take it out.
        _pages.RemoveAll(p => !p.Mods.Busy && !p.Mods.Bringing);
        if (_pages.Find(p => p.Game.Profile.Id == game.Profile.Id) is not { } model)
        {
            GameModel? page = null;
            // One that is still at something may have something to say when another is on the screen.
            _pages.Add(model = page = new GameModel(_hub, game, m => Say(page is null || Screen == page || _opening == page ? m : $"{page.Name}: {m}"), _pictures, _voice));
            model.Mods.Landed += () => { if (Screen == model) Wanted?.Invoke(); };
            model.Mods.Echo += m => (Toast, _toast) = (m, default);
        }
        else model.Mods.Nexus.ComeBack();
        _opening = model;
        Screen = model;
        _opening = null;
    }
    private GameModel? _opening;

    private void ActiveChanged()
    {
        _played |= _hub.Active is not null;
        // What was noted while playing is looked at now, when there is time for it.
        if (_hub.Active is null && _noted && !_hub.Restarting) // that one comes back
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
    [RelayCommand] private void Leave() { if (Screen is GameModel { Tab: 1, Mods.Nexus: { IsOpen: true } nexus }) nexus.Back(); else GoUp(); }
    private void ToReports()
    {
        Clear(asked: !_noted); // with something noted, it is the game that has closed
        // A new one would not know what this one is still sending or being told.
        if (_reports is not { Doing: Doing.Sending or Doing.Talking })
        {
            _reports = new(_hub, _voice, Say);
            _reports.PropertyChanged += (_, c) => { if (c.PropertyName == nameof(ReportsModel.Doing)) OnPropertyChanged(nameof(CanGoBack)); };
        }
        _fromSettings = false;
        Screen = _reports;
    }
    [RelayCommand] private void ToSettings() { Toast = ""; Settings.StartOver(); Screen = Settings; }
    private bool _fromSettings; // the player went to the reports from there
    private void GoUp() { if (Screen is ReportsModel && _fromSettings) ToSettings(); else ToLibrary(); }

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
        Settings.StopLearning();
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
