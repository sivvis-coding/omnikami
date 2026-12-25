using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Games;
using SoraKami.Mods;
using SoraKami.Performance;
using SoraKami.Performance.Settings;
using SoraKami.Windows;

namespace SoraKami.App.Models;

/// <summary>One recommendation, with the button that carries it out.</summary>
public sealed partial class AdviceCard(Advice advice, Action<AdviceCard> act, string? file = null) : ObservableObject
{
    public Advice Advice { get; } = advice;
    public string Title => Advice.Title;
    public string Why => Advice.Why;
    public string Trust => Advice.Tested ? "Comprobado en esta consola" : "Por probar en esta consola";
    /// <summary>The settings file it would change. Game folders are written by anybody, so the player gets to see it.</summary>
    public string? Changes => Advice.Set is not null && file is not null ? $"Cambia el fichero {file}" : null;
    public string? Action => Advice switch
    {
        { Set: not null } or { Driver: not null } => "Aplicar",
        { ModId: not null } => "Ver el mod",
        _ => null,
    };
    public bool HasAction => Action is not null;
    /// <summary>In the widget the game is open, so its settings file cannot be touched and mods cannot be installed.</summary>
    public bool NeedsClosedGame => Advice.Set is not null || Advice.ModId is not null;
    public bool InGame => Advice is { Driver: not null, Set: null };
    [RelayCommand] private void Act() => act(this);
}

/// <summary>One option of the graphics, with a button on each side.</summary>
public sealed partial class KnobRow(Knob knob, Action<Option, string> to) : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Now))] public partial Knob Knob { get; set; } = knob;
    public string Name => Knob.Name;
    public string Now => Knob.Now;
    public string LessName => $"Menos: {Name}";
    public string MoreName => $"Más: {Name}";
    // At the end of the way the button stays: if it went, the gamepad would be left on another one.
    [RelayCommand] private void Less() { if (Knob.Less is { } value) to(Knob.Option, value); }
    [RelayCommand] private void More() { if (Knob.More is { } value) to(Knob.Option, value); }
}

public sealed partial class PerformanceModel : ObservableObject
{
    public static readonly int[] Presets = [30, 40, 60];

    private readonly GameHub _hub;
    private readonly KnownGame _game;
    private readonly Action<string> _say;
    private readonly Action _showMods;
    private FrameStats _stats = FrameStats.Empty;
    private (SavedGame, bool, bool, bool) _seen; // the last time that everything was looked at

    [ObservableProperty] public partial string Headline { get; private set; } = "";
    [ObservableProperty] public partial string Detail { get; private set; } = "";
    /// <summary>The number on the display, and whether there is one to show.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(FpsText))] public partial string Fps { get; private set; } = "";
    /// <summary>Null while there is nothing measured.</summary>
    [ObservableProperty] public partial double? Average { get; private set; }
    [ObservableProperty] public partial Mood Mood { get; private set; }
    [ObservableProperty] public partial bool HasNumbers { get; private set; }
    [ObservableProperty] public partial string CapText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<double> Recent { get; private set; } = [];
    [ObservableProperty] public partial int? Wanted { get; private set; }
    public string FpsText => $"{Fps} FPS";
    [ObservableProperty] public partial int Custom { get; private set; } = 45;
    [ObservableProperty] public partial Symptom? Symptom { get; private set; }
    [ObservableProperty] public partial bool CanUndo { get; private set; }
    [ObservableProperty] public partial bool AskPermission { get; private set; }
    [ObservableProperty] public partial string PermissionText { get; private set; } = "";
    [ObservableProperty] public partial bool CanGrant { get; private set; }
    [ObservableProperty] public partial bool NothingToAdvise { get; private set; }
    public ObservableCollection<AdviceCard> Advice { get; } = [];
    /// <summary>For the widget: first what can be done without closing the game.</summary>
    public IReadOnlyList<AdviceCard> AdviceInGame => [.. Advice.OrderByDescending(a => a.InGame)];

    private (Proposal What, Situation Now)? _all;
    /// <summary>All that can be done of what is recommended, a line for each change, or nothing if its own button is enough.</summary>
    [ObservableProperty] public partial string AllText { get; private set; } = "";
    public string AllWhen => Session is null ? "Lo verás la próxima vez que abras el juego." : "Lo del driver, ahora. Los gráficos y la pantalla, en cuanto cierres el juego.";

    public PerformanceModel(GameHub hub, KnownGame game, Action<string> say, Action showMods)
    {
        (_hub, _game, _say, _showMods) = (hub, game, say, showMods);
        Refresh();
    }

    private GamePlan Plan => _hub.Saved(_game.Profile.Id).Plan;
    private GameSession? Session => _hub.SessionOf(_game);

    // Only what is being done is marked, or what will be when the game is open.
    private int? Done => Session?.Limits == false ? null : Plan.Target;
    public bool Is30 => Done == 30;
    public bool Is40 => Done == 40;
    public bool Is60 => Done == 60;
    public bool IsCustom => Done is { } t && !Presets.Contains(t);
    public bool IsFree => Plan.Target is null && Session?.State.Cap is null;
    /// <summary>What they chose is not being done.</summary>
    public bool CanPutBack => Plan.Target is not null && Session?.Limits == false;
    [RelayCommand] private void PutBack() => Change(plan => plan);
    public bool Auto => Plan.Auto;
    public string AutoText => Auto ? "Automático: sí" : "Automático: no";
    public bool IsBlurry => Symptom == Games.Symptom.Blurry;
    public bool IsStutter => Symptom == Games.Symptom.Stutter;

    [RelayCommand]
    private void Pick(string fps)
    {
        int? target = fps switch { "free" => null, "custom" => Custom, _ => int.Parse(fps) };
        Change(plan => plan.At(target));
    }

    [RelayCommand]
    private void Step(string by)
    {
        Custom = Math.Clamp(Custom + int.Parse(by), GamePlan.LowestTarget, GamePlan.HighestTarget);
        Change(plan => plan.At(Custom));
    }

    [RelayCommand] private void ToggleAuto() => Change(plan => plan with { Auto = !plan.Auto }, limit: Plan.Target is not null);

    [RelayCommand]
    private void Feel(string symptom)
    {
        var s = Enum.Parse<Symptom>(symptom);
        Symptom = Symptom == s ? null : s;
        Refresh();
    }

    [RelayCommand]
    private async Task Grant()
    {
        if (await _hub.Handheld.Grant()) _say("Hecho. Cierra la sesión de Windows y vuelve a entrar para que cuente.");
        else _say("Windows no ha dado el permiso. Puedes intentarlo otra vez.");
        Refresh();
    }

    /// <summary>Everything the app changed for this game goes back to how it was.</summary>
    [RelayCommand]
    private void Undo()
    {
        try { _say(_hub.Undo(_game)); }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Refresh();
    }

    private void Change(Func<GamePlan, GamePlan> to, bool limit = true)
    {
        try { _hub.SetPlan(_game, to(_hub.PlanOf(_game)), limit); }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Refresh();
    }

    private void Act(AdviceCard card)
    {
        try
        {
            if (card.Advice.Set is { } set)
            {
                if (_hub.SettingsOf(_game) is not { } settings) { _say("Abre el juego una vez para que sepa dónde está."); return; }
                if (settings.Apply(set).Count == set.Count) { _say("Esta versión del juego no tiene ese ajuste."); return; }
                _hub.Keep(_game); // from here on nobody could tell what has helped
            }
            if (card.Advice.Driver is { } driver) _hub.SetPlan(_game, _hub.PlanOf(_game).And(driver), limit: false);
            if (card.Advice.ModId is not null) _showMods();
            else _say(card.Advice.Set is not null ? "Hecho. Lo verás la próxima vez que abras el juego."
                : Session is not { } s ? "Guardado. Se activará al abrir el juego y se quitará al cerrarlo." : s.Failed ?? "Hecho. Se quitará al cerrar el juego.");
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Refresh();
    }

    /// <summary>New measurements while playing. Only the text changes, so that the cards do not move under the player's thumb.</summary>
    public void Show(LiveState live)
    {
        bool first = _stats.Frames == 0 && live.Stats.Frames > 0;
        _stats = live.Stats;
        Describe(live);
        OnPropertyChanged(nameof(WattsText));
        if (first) Refresh(); else CatchUp();
    }

    private (SavedGame, bool, bool, bool) Now => (_hub.Saved(_game.Profile.Id) with { ExePath = null }, Session?.State.Ours != false, Session?.State.Screen == ScreenMode.Exclusive, Session?.Escapes == true);

    /// <summary>What has been chosen may have been changed from another window, or from another part of this one.</summary>
    public void CatchUp() { if (Now != _seen) Refresh(); }

    public void Refresh()
    {
        _seen = Now;
        if (Plan.Target is { } t && !Presets.Contains(t)) Custom = t;
        if (Session is { } s)
        {
            _stats = s.Overall;
            Describe(s.State);
        }
        else if (_hub.Log.Read(_game.Profile.Id) is { Count: > 0 } history)
        {
            _stats = history[^1].Stats;
            var verdict = Diagnosis.Explain(history[^1], history);
            Mood = Mood.Calm;
            Headline = "Última partida";
            Display(_stats, LiveState.Real(history[^1].FinalCap), history[^1].ChosenFps, []);
            Detail = verdict.Summary;
        }
        else
        {
            (HasNumbers, Average, Mood) = (false, null, Mood.Asleep);
            Headline = "Aún no lo he visto en marcha";
            Detail = "Elige cómo quieres jugar y abre el juego. Yo mido mientras tanto.";
        }

        var permission = _hub.Handheld.Permission();
        AskPermission = permission != Permission.Granted;
        CanGrant = permission == Permission.Missing;
        PermissionText = permission == Permission.NeedsSignOut
            ? NotAllowed(permission)!
            : "Para medir los FPS, Windows pide un permiso una sola vez. Te añade al grupo «Usuarios del registro de rendimiento», nada más.";
        ShowAdvice();
        OnPropertyChanged(string.Empty); // everything that comes from the plan
    }

    /// <summary>Why it cannot measure, and what to do about it wherever the player is. Null if it can.</summary>
    public static string? NotAllowed(Permission permission) => permission switch
    {
        Permission.Granted => null,
        Permission.NeedsSignOut => "Permiso concedido. Cierra la sesión de Windows y vuelve a entrar para empezar a medir.",
        _ => "Me falta el permiso de Windows para medir. Me lo das en la ventana entera, en Rendimiento.",
    };

    private void ShowAdvice()
    {
        string? file = null;
        try { (CanUndo, file) = (_hub.CanUndo(_game), _hub.SettingsOf(_game)?.Where); }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Advice.Clear();
        var now = _hub.SituationOf(_game, _say);
        foreach (var a in Advisor.Advise(now, Symptom)) Advice.Add(new(a, Act, file));
        NothingToAdvise = Advice.Count == 0;
        ShowKnobs(now);
        ShowMode(now);
        if (!CanRestart) AsksRestart = false;
        // In the panel, what changes the game has no button of its own.
        bool useful = Advice.Count(a => a.Advice is { Set: not null } or { Driver: not null }) > 1 || Session is not null && Advice.Any(a => a.Advice.Set is not null);
        _all = useful && Proposal.All(Advice.Select(a => a.Advice), Symptom, now) is { } what ? (what, now) : null;
        AllText = _all is { } all && Proposals.Changes(all.What, all.Now) is var (atOnce, later) ? string.Join('\n', atOnce.Concat(later)) : "";
    }

    // --- one button for all of it ---

    public bool IsPerformance => _hub.Saved(_game.Profile.Id).Mode == PlayMode.Performance;
    public bool IsQuality => _hub.Saved(_game.Profile.Id).Mode == PlayMode.Quality;
    /// <summary>What comes next, or how far it has got in this game.</summary>
    [ObservableProperty] public partial string ModeText { get; private set; } = "";
    /// <summary>A mod that would do it better, if there is one.</summary>
    [ObservableProperty] public partial string? BetterMod { get; private set; }
    [RelayCommand] private void SeeMod() => _showMods();

    /// <summary>The watts can be changed here, and there is a limit to hold with fewer.</summary>
    public bool CanSave => Plan.Target is not null && _hub.Handheld.Power?.Most is not null;
    public bool Saving => Plan.Saving;
    public string SavingText => Saving ? "Ahorrar vatios: sí" : "Ahorrar vatios: no";
    [RelayCommand] private void ToggleSaving() => Change(plan => plan with { Saving = !plan.Saving }, limit: false);
    /// <summary>What has been found, or whether it is worth looking.</summary>
    public string? WattsText => !CanSave ? null : Session is { } s ? s.State switch
        {
            { Watts: { } watts, Found: true, Cap: { } cap } => $"Te basta con {watts} W para ir a {cap} FPS.",
            { Watts: { } watts } => $"Buscando los vatios justos: ahora {watts} W.",
            { Plan.Saving: false, Cap: { } cap, Stats: { Frames: > 0, GpuShare: < .8, CpuShare: < .8 } stats } when stats.Reaches(cap) => $"Va a {cap} FPS y le sobra potencia. Puede ir igual con menos vatios.",
            _ => null,
        }
        : _hub.Saved(_game.Profile.Id).Enough is { } enough ? $"La última vez bastaron {enough.Watts} W para ir a {enough.Fps} FPS." : null;

    /// <summary>What there is with the charger, or without it, when it is not the same.</summary>
    public string? OtherText => _hub.Saved(_game.Profile.Id) is { Other: { } other } saved && (other.Target, other.Saving) != (saved.Plan.Target, saved.Plan.Saving)
        ? $"Esto es {GameHub.With(saved.Battery)}. {char.ToUpper(GameHub.With(!saved.Battery)[0])}{GameHub.With(!saved.Battery)[1..]}: {GameHub.Say(other.Target, other.Saving)}." : null;

    /// <summary>Something is waiting for the game to be closed.</summary>
    public bool CanRestart => Session is not null && !_hub.Restarting && _hub.Saved(_game.Profile.Id) is { Later: not null } or { Restore: true };
    public bool OffersRestart => CanRestart && !AsksRestart;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(OffersRestart))] public partial bool AsksRestart { get; private set; }
    [RelayCommand] private void AskRestart() => AsksRestart = true;
    [RelayCommand] private void LeaveRestart() => AsksRestart = false;
    [RelayCommand]
    private void Restart()
    {
        AsksRestart = false;
        _say(_hub.Restart(_game));
        OnPropertyChanged(string.Empty);
    }

    public bool More { get => _hub.MoreOptions; private set { _hub.MoreOptions = value; OnPropertyChanged(); } }
    [RelayCommand] private void ToggleMore() => More = !More;

    private Proposal For(PlayMode mode, Situation now) => Proposal.For(mode, now, _hub.Handheld.RefreshHz(), IsPerformance && IsShort(now));
    private bool IsShort(Situation now) => _hub.Tried(_game) && now.Stats.Frames > 0 && !now.Stats.Reaches(Advisor.Smooth);

    [RelayCommand]
    private void Play(string mode)
    {
        var (picked, now) = (Enum.Parse<PlayMode>(mode), _hub.SituationOf(_game, _say));
        try
        {
            _hub.Carry(_game, For(picked, now), now, picked);
            if (Session?.Failed is { } failed) _say(failed);
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Refresh();
    }

    private void ShowMode(Situation now)
    {
        var saved = _hub.Saved(_game.Profile.Id);
        bool known = Proposals.HasLevels(now);
        var better = saved.Mode is not { } wanted ? null
            : _game.Profile.Recipes.GetValueOrDefault(wanted == PlayMode.Quality ? Games.Symptom.Blurry : Games.Symptom.Stutter)?.Select(r => r.Mod).FirstOrDefault(m => m is not null);
        BetterMod = _game.Profile.Mods.FirstOrDefault(m => m.Id == better && !now.Mods.Contains(m.Id))?.Name is { } name ? $"Con el mod {name} iría mejor" : null;
        ModeText = saved.Mode switch
        {
            null => "Elige uno y yo me encargo del resto.",
            _ when saved.Later is not null && Session is not null => "Los FPS, ya. Los gráficos cambian en cuanto cierres el juego.",
            { } mode when !_hub.Tried(_game) || now.Stats.Frames == 0 => known ? "Listo. Juega un rato y te digo cómo va."
                : $"No sé cambiar los gráficos de este juego: ponlos en {(mode == PlayMode.Quality ? "alto" : "medio")} en su menú. De los FPS me encargo yo.",
            PlayMode.Performance when IsShort(now) && For(PlayMode.Performance, now).Set.Count > 0 => $"Va a {now.Stats.AvgFps:0} FPS. Pulsa Rendimiento otra vez y le saco más.",
            PlayMode.Performance when IsShort(now) => $"Este juego da para {now.Stats.AvgFps:0} FPS como mucho.",
            PlayMode.Performance => $"Va a {now.Stats.AvgFps:0} FPS.",
            _ when now.Stats.Reaches(Advisor.Smooth) => "Va a 60 FPS también en Calidad.",
            _ when !now.Stats.Reaches(TargetKeeper.Floor) => $"En Calidad se queda en {now.Stats.AvgFps:0} FPS. Le va mejor Rendimiento.",
            _ => $"En Calidad va a {now.Stats.AvgFps:0} FPS.",
        };
    }

    // --- the graphics by hand ---

    public ObservableCollection<KnobRow> Knobs { get; } = [];
    [ObservableProperty] public partial bool HasKnobs { get; private set; }
    [ObservableProperty] public partial bool Adjusting { get; private set; }
    public string KnobsWhen => Session is null ? "Lo verás la próxima vez que abras el juego." : "Lo cambio en cuanto cierres el juego.";
    [RelayCommand] private void Adjust() => Adjusting = !Adjusting;

    private void ShowKnobs(Situation now)
    {
        var knobs = Proposals.Knobs(now);
        // The same rows, so that the gamepad stays where it is.
        if (knobs.Select(k => k.Option).SequenceEqual(Knobs.Select(k => k.Knob.Option))) foreach (var (row, knob) in Knobs.Zip(knobs)) row.Knob = knob;
        else
        {
            Knobs.Clear();
            foreach (var knob in knobs) Knobs.Add(new(knob, (option, value) => Change(_ => new Dictionary<Option, string> { [option] = value })));
        }
        HasKnobs = knobs.Count > 0;
    }

    private void Change(Func<Situation, IReadOnlyDictionary<Option, string>> to)
    {
        var now = _hub.SituationOf(_game, _say);
        var what = new Proposal(Goal.Other, now.Plan, to(now));
        if (what.Set.Count == 0) { _say("Ya está así."); return; }
        if (Proposals.Against(what, now) is { } why) { _say(why); return; }
        try { _hub.Carry(_game, what, now); }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Refresh();
    }

    /// <summary>Like agreeing on it in the panel: at once what can be, the rest when the game is closed, and it can be undone.</summary>
    [RelayCommand]
    private void ApplyAll()
    {
        if (_all is not { } all) return;
        try
        {
            _hub.Carry(_game, all.What, all.Now);
            var mind = Session is null ? "" : Proposals.Mind(all.What, all.Now);
            _say(Session?.Failed ?? $"{(all.What.Set.Count == 0 ? "Hecho." : Session is null ? "Hecho. Lo verás la próxima vez que abras el juego." : "Hecho. Los gráficos y la pantalla, en cuanto cierres el juego.")} {mind}".TrimEnd());
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Refresh();
    }

    private void Display(FrameStats stats, int? cap, int? wanted, IReadOnlyList<double> recent) =>
        (HasNumbers, Average, Fps, CapText, Wanted, Recent) = (true, stats.AvgFps, $"{stats.AvgFps:0}", cap is { } c ? $"límite {c}" : "sin límite", wanted, recent);

    private void Describe(LiveState live)
    {
        // What they chose and what there is are two things, and only the first one is a goal.
        var lost = live is { Ours: false, Plan.Target: { } chosen } ? $"Tu límite de {chosen} no está puesto" : null;
        Mood = lost is not null || live.Ignored || live is { Stats.Frames: > 0, Cap: { } most } && !live.Stats.Reaches(most) ? Mood.Startled : Mood.Calm;
        if (live.Paused)
        {
            (HasNumbers, Average, Mood) = (false, null, lost is null ? Mood.Asleep : Mood);
            Headline = lost ?? "En pausa";
            Detail = live.Message.Length > 0 ? live.Message
                : $"El juego está parado o minimizado.{(Session?.Recent(1) is [var before] ? $" Antes iba a {before:0} FPS." : "")} Vuelve a él y sigo midiendo.";
            return;
        }
        if (live.Stats.Frames == 0)
        {
            var why = NotAllowed(_hub.Handheld.Permission());
            (HasNumbers, Average) = (false, null);
            Headline = lost ?? (why is null ? "Midiendo…" : "Sin medir");
            Detail = live.Message.Length > 0 ? live.Message : why ?? "Vuelve al juego y dame unos segundos de partida.";
            return;
        }
        Display(live.Stats, live.Cap, live.Plan.Target, Session?.Recent(Views.Graph.Count) ?? []);
        Headline = lost ?? live switch
        {
            { Cap: null } => "Sin límite",
            { Ignored: true } => "Este juego no hace caso al límite",
            { Cap: { } now, Plan.Target: { } wanted } when now < wanted => _hub.Saved(_game.Profile.Id).Mode is null ? $"Ajustado a {now}" : $"Estable a {now}",
            { Cap: { } now, Ours: true } when !live.Stats.Reaches(now) => $"No llega a {now}",
            { Cap: { } now } when !live.Stats.Reaches(now) => "No llega a su límite", // nobody has chosen it here
            _ => "Va fino",
        };
        Detail = live switch
        {
            { Message.Length: > 0 } => live.Message,
            { Ignored: true, Screen: ScreenMode.Window } => $"El juego va a {live.Stats.AvgFps:0} con el límite en {live.Cap}: el de AMD solo es seguro en pantalla completa exclusiva, y ahora está en ventana o sin bordes. {OwnLimit(live.Cap!.Value)}",
            { Ignored: true } => $"El driver tiene puesto el límite de {live.Cap}, pero el juego va a {live.Stats.AvgFps:0}. {OwnLimit(live.Cap!.Value)}",
            { Cap: { } now, Plan.Target: { } wanted } when now < wanted && _hub.Saved(_game.Profile.Id).Mode is not null => "Es lo más alto que aguanta sin tirones en esta zona.",
            { Cap: { } now, Plan.Target: { } wanted } when now < wanted => $"No aguanta {wanted} FPS, así que lo mantengo en {now}. {Diagnosis.WhatLimits(live.Stats, wanted)}",
            _ => Diagnosis.WhatLimits(live.Stats, live.Plan.Target),
        };
    }

    /// <summary>What is left when the driver cannot hold the game: the limit of the game itself, if it has one.</summary>
    private string OwnLimit(int fps) => Advice.Any(a => a.Advice.Set?.ContainsKey(Option.FrameCap) == true)
        ? "Prueba con el del propio juego: lo tienes en «Más opciones», para cuando lo cierres."
        : $"Si el juego tiene su propio límite de FPS, ponlo en {fps} en sus opciones.";
}
