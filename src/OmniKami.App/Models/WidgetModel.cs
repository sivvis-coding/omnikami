using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace OmniKami.App.Models;

/// <summary>
/// What fits beside a game without leaving it: how it runs, the FPS, what to change, the trophy to go for, and a way to note
/// what goes wrong by saying it. Shows the open game, or nothing if there is none.
/// </summary>
public sealed partial class WidgetModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly Action _hide, _openApp;
    private int _notes;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasGame), nameof(Name), nameof(BackText), nameof(OnPerformance), nameof(OnTrophies), nameof(HasTabs))] public partial GameModel? Game { get; private set; }
    [ObservableProperty] public partial string Toast { get; private set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(OnPerformance), nameof(OnTrophies))] public partial int Tab { get; private set; }
    public bool HasGame => Game is not null;
    public string BackText => HasGame ? "Volver" : "Cerrar";
    public string Name => Game?.Name ?? "Ningún juego abierto";
    public bool OnPerformance => HasGame && Tab == 0;
    public bool OnTrophies => HasGame && Tab == 1;
    /// <summary>The whole panel is for the voice, until something has been noted or the player leaves it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasTabs))] public partial bool Noting { get; private set; }
    public bool HasTabs => HasGame && !Noting;
    public ListenModel Voice { get; }

    public WidgetModel(GameHub hub, ListenModel voice, Action<Action> onScreen, Action hide, Action openApp)
    {
        (_hub, Voice, _hide, _openApp) = (hub, voice, hide, openApp);
        hub.Live += s => onScreen(() => Game?.Performance.Show(s));
        hub.Marked += id => onScreen(() => { if (Game?.Game.Profile.Id == id) Game.Trophies.CatchUp(); });
        hub.ActiveChanged += () => onScreen(() => { if (Shown) Refresh(); });
    }

    /// <summary>Out of sight it does nothing: a game that is starting needs the machine for itself.</summary>
    public bool Shown { get; private set; }
    public void Appear() { Shown = true; Refresh(); }
    public void Disappear() { Shown = false; Game = null; Away(); }
    /// <summary>Another window is in front. The microphone is never open for somebody who is looking at something else.</summary>
    public void Away() { Voice.Leave(); Noting = false; }

    private void Refresh()
    {
        Toast = "";
        if (_hub.Active is not { } active) Game = null;
        else Game = new(_hub, active, Say);
        if (Tab == 1) _ = Game?.Trophies.Load();
    }

    [RelayCommand]
    private void Pick(string tab)
    {
        Tab = int.Parse(tab);
        if (Tab == 1) _ = Game?.Trophies.Load();
    }

    public void MoveTab(int by) { if (!Noting) Pick($"{(Tab + by + 2) % 2}"); }

    private void Say(string message) { Toast = message; _hub.Remember(message); }

    /// <summary>Notes something that is wrong: opens the microphone and, when the player goes quiet, keeps it and gives the game back.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task Note()
    {
        if (Noting) { Voice.PressFirst(); return; }
        (Noting, Toast) = (true, "");
        int note = ++_notes;
        bool Here() => Noting && note == _notes; // and has not gone, or even started with another one
        var facts = Task.Run(() => Facts.Now(_hub)); // how things are now, not when the words are ready
        try
        {
            if (await Voice.Listen("¿Qué ha fallado?", "Cuéntamelo. Cuando te calles lo apunto y vuelves a lo tuyo.", TimeSpan.FromSeconds(2)) is not { } words) return;
            await Task.Run(async () => _hub.Note(words, await facts));
            if (Here() && await Voice.Tell("Apuntado", $"«{words}»", BackText, Glance)) _hide();
        }
        catch (Exception e) when (Trouble.Expected(e))
        {
            var why = $"No he podido apuntarlo. {Trouble.Text(e)}";
            if (Here()) Say(why); else _hub.Tell(why);
        }
        finally { if (Here()) Noting = false; }
    }
    /// <summary>Enough to see that it has been noted.</summary>
    internal TimeSpan Glance { get; init; } = TimeSpan.FromSeconds(1.8);

    /// <returns>False if there is nothing to go back from, except the panel itself.</returns>
    public bool Back() => Noting && Voice.GiveUp();

    [RelayCommand] private void Next() => Game?.Trophies.Move(1);
    [RelayCommand] private void Previous() => Game?.Trophies.Move(-1);
    [RelayCommand] private void Hide() => _hide();
    [RelayCommand] private void OpenApp() { _hide(); _openApp(); }
}
