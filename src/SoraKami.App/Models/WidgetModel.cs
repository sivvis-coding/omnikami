using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SoraKami.App.Models;

/// <summary>
/// What fits beside a game without leaving it: how it runs, the FPS, what to change, the trophy to go for, somebody to ask, and a
/// way to note what goes wrong by saying it. Shows the open game; without one there is still somebody to ask.
/// </summary>
public sealed partial class WidgetModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly Action _hide, _openApp;
    private int _heard;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasGame), nameof(Name), nameof(BackText), nameof(OnPerformance), nameof(OnTrophies))] public partial GameModel? Game { get; private set; }
    [ObservableProperty] public partial string Toast { get; private set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(OnPerformance), nameof(OnTrophies), nameof(OnAssistant))] public partial int Tab { get; private set; }
    public bool HasGame => Game is not null;
    public string BackText => HasGame ? "Volver" : "Cerrar";
    public string Name => Game?.Name ?? "Ningún juego abierto";
    public bool OnPerformance => HasGame && Tab == 0;
    public bool OnTrophies => HasGame && Tab == 1;
    public bool OnAssistant => Tab == 2;
    /// <summary>The whole panel is for listening, until there are words or the player leaves it.</summary>
    [ObservableProperty] public partial bool Hearing { get; private set; }
    public ListenModel Voice { get; }
    public AssistantModel Assistant { get; }

    /// <param name="openApp">Opens the whole window once the panel is out of the way.</param>
    public WidgetModel(GameHub hub, ListenModel voice, Action<Action> onScreen, Action hide, Action openApp)
    {
        (_hub, Voice, _hide, _openApp) = (hub, voice, hide, openApp);
        Assistant = new(hub, Hear, () => Game, Say, onScreen);
        hub.Live += s => onScreen(() => Game?.Performance.Show(s));
        hub.PlanChanged += id => onScreen(() => { if (Game?.Game.Profile.Id == id) Game.Performance.CatchUp(); });
        hub.Marked += id => onScreen(() => { if (Game?.Game.Profile.Id == id) Game.Trophies.CatchUp(); });
        // Over a game that asks before it closes, nobody sees the whole window, where this is said too.
        hub.Message += m => onScreen(() => { if (Shown && hub.Restarting) Toast = m; });
        hub.ActiveChanged += () => onScreen(() =>
        {
            if (!Shown) return;
            if (hub.Restarting) hide(); // the game comes back, and this would be over it
            else Refresh();
        });
    }

    /// <summary>Out of sight it does nothing: a game that is starting needs the machine for itself.</summary>
    public bool Shown { get; private set; }
    public void Appear()
    {
        Shown = true;
        Refresh();
        if (Assistant.Judge()) Tab = 2;
    }
    public void Disappear() { Shown = false; Game = null; Away(); }
    /// <summary>The game has gone because the panel has come: it is in exclusive full screen, where nothing can be over it.</summary>
    public void PutAway()
    {
        if (HasGame && Toast.Length == 0) Say("El juego se ha minimizado porque está en pantalla completa exclusiva. Con «Volver» lo recuperas. Para verme encima, elige «sin bordes» en sus opciones de pantalla.");
    }
    /// <summary>Another window is in front. Nobody is listened to, nor talked to, while looking at something else.</summary>
    public void Away() { Assistant.Leave(); Voice.Leave(); Hearing = false; }

    private void Refresh()
    {
        Toast = "";
        if (_hub.Active is not { } active) Game = null;
        else Game = new(_hub, active, Say);
        if (Tab == 1) _ = Game?.Trophies.Load();
        Assistant.Refresh();
    }

    [RelayCommand]
    private void Pick(string tab)
    {
        Tab = int.Parse(tab);
        if (Tab == 0) Game?.Performance.Refresh(); // it may have been changed by talking
        if (Tab == 1) _ = Game?.Trophies.Load();
        if (Tab == 2) Assistant.Refresh(); // or by hand
    }

    /// <summary>Listens at once, without anything else to press. Pressed while listening, that was all.</summary>
    public void TalkNow()
    {
        if (Hearing) { Voice.PressFirst(); return; }
        Tab = 2;
        _ = Assistant.TalkNow();
    }

    /// <returns>False while there are no tabs to be seen.</returns>
    public bool MoveTab(int by) { if (!Hearing) Pick($"{(Tab + by + 3) % 3}"); return !Hearing; }

    private void Say(string message) { Toast = message; _hub.Remember(message); }

    /// <summary>The panel is for listening from now on.</summary>
    /// <returns>Whether it is still for this, and not gone or even listening to something else.</returns>
    private Func<bool> Listening()
    {
        (Hearing, Toast) = (true, "");
        int mine = ++_heard;
        return () => Hearing && mine == _heard;
    }

    private async Task<string?> Hear(string question, string hint, TimeSpan silence)
    {
        var here = Listening();
        try { return await Voice.Listen(question, hint, silence); }
        finally { if (here()) Hearing = false; }
    }

    /// <summary>Notes something that is wrong: opens the microphone and, when the player goes quiet, keeps it and gives the game back.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task Note()
    {
        if (Hearing) { Voice.PressFirst(); return; }
        Assistant.Hush();
        var here = Listening();
        var facts = Task.Run(() => Facts.Now(_hub)); // how things are now, not when the words are ready
        try
        {
            if (await Voice.Listen("¿Qué ha fallado?", "Cuéntamelo. Cuando te calles lo apunto y vuelves a lo tuyo.", TimeSpan.FromSeconds(2)) is not { } words) return;
            await Task.Run(async () => _hub.Note(words, await facts));
            if (here() && await Voice.Tell("Apuntado", $"«{words}»", BackText, Glance)) _hide();
        }
        catch (Exception e) when (Trouble.Expected(e))
        {
            var why = $"No he podido apuntarlo. {Trouble.Text(e)}";
            if (here()) Say(why); else _hub.Tell(why);
        }
        finally { if (here()) Hearing = false; }
    }
    /// <summary>Enough to see that it has been noted.</summary>
    internal TimeSpan Glance { get; init; } = TimeSpan.FromSeconds(1.8);

    /// <returns>False if there is nothing to go back from, except the panel itself.</returns>
    public bool Back() => Hearing ? Voice.GiveUp() : (OnAssistant || Assistant.Talking) && Assistant.GiveUp();

    [RelayCommand] private void Next() => Game?.Trophies.Move(1);
    [RelayCommand] private void Previous() => Game?.Trophies.Move(-1);
    [RelayCommand] private void Hide() => _hide();
    [RelayCommand] private void OpenApp() { _openApp(); _hide(); }
}
