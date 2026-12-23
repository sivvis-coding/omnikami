using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace OmniKami.App.Models;

/// <summary>
/// What fits beside a game without leaving it: how it runs, the FPS, what to change and the trophy to go for.
/// Shows the open game, or nothing if there is none.
/// </summary>
public sealed partial class WidgetModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly Action _hide, _openApp;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasGame), nameof(Name), nameof(BackText))] public partial GameModel? Game { get; private set; }
    [ObservableProperty] public partial string Toast { get; private set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(OnPerformance), nameof(OnTrophies))] public partial int Tab { get; private set; }
    public bool HasGame => Game is not null;
    public string BackText => HasGame ? "Volver al juego" : "Cerrar";
    public string Name => Game?.Name ?? "Ningún juego abierto";
    public bool OnPerformance => HasGame && Tab == 0;
    public bool OnTrophies => HasGame && Tab == 1;

    public WidgetModel(GameHub hub, Action<Action> onScreen, Action hide, Action openApp)
    {
        (_hub, _hide, _openApp) = (hub, hide, openApp);
        hub.Live += s => onScreen(() => Game?.Performance.Show(s));
        hub.Marked += id => onScreen(() => { if (Game?.Game.Profile.Id == id) Game.Trophies.CatchUp(); });
        hub.ActiveChanged += () => onScreen(() => { if (Shown) Refresh(); });
    }

    /// <summary>Out of sight it does nothing: a game that is starting needs the machine for itself.</summary>
    public bool Shown { get; private set; }
    public void Appear() { Shown = true; Refresh(); }
    public void Disappear() { Shown = false; Game = null; }

    private void Refresh()
    {
        Toast = "";
        if (_hub.Active is not { } active) Game = null;
        else Game = new(_hub, active, m => Toast = m);
        OnPropertyChanged(nameof(OnPerformance));
        OnPropertyChanged(nameof(OnTrophies));
        if (Tab == 1) _ = Game?.Trophies.Load();
    }

    [RelayCommand]
    private void Pick(string tab)
    {
        Tab = int.Parse(tab);
        if (Tab == 1) _ = Game?.Trophies.Load();
    }

    public void MoveTab(int by) => Pick($"{(Tab + by + 2) % 2}");

    [RelayCommand] private void Next() => Game?.Trophies.Move(1);
    [RelayCommand] private void Previous() => Game?.Trophies.Move(-1);
    [RelayCommand] private void Hide() => _hide();
    [RelayCommand] private void OpenApp() { _hide(); _openApp(); }
}
