using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Games;
using OmniKami.Mods;
using OmniKami.Performance;
using OmniKami.Performance.Settings;
using OmniKami.Windows;

namespace OmniKami.App.Models;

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
    public bool InGame => Advice.Driver is not null;
    [RelayCommand] private void Act() => act(this);
}

public sealed partial class PerformanceModel : ObservableObject
{
    public static readonly int[] Presets = [30, 40, 60];
    public const int MinTarget = 20, MaxTarget = 120;

    private readonly GameHub _hub;
    private readonly KnownGame _game;
    private readonly Action<string> _say;
    private readonly Action<string> _showMod;
    private FrameStats _stats = FrameStats.Empty;

    [ObservableProperty] public partial string Headline { get; private set; } = "";
    [ObservableProperty] public partial string Detail { get; private set; } = "";
    /// <summary>The number on the display, and whether there is one to show.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(FpsText))] public partial string Fps { get; private set; } = "";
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

    public PerformanceModel(GameHub hub, KnownGame game, Action<string> say, Action<string> showMod)
    {
        (_hub, _game, _say, _showMod) = (hub, game, say, showMod);
        if (Plan.Target is { } t && !Presets.Contains(t)) Custom = t;
        Refresh();
    }

    private GamePlan Plan => _hub.Saved(_game.Profile.Id).Plan;
    private GameSession? Session => _hub.Active?.Profile.Id == _game.Profile.Id ? _hub.Session : null;

    public bool Is30 => Plan.Target == 30;
    public bool Is40 => Plan.Target == 40;
    public bool Is60 => Plan.Target == 60;
    public bool IsCustom => Plan.Target is { } t && !Presets.Contains(t);
    public bool IsFree => Plan.Target is null;
    public bool Auto => Plan.Auto;
    public string AutoText => Auto ? "Ajuste automático: sí" : "Ajuste automático: no";
    public string AutoShort => Auto ? "Auto: sí" : "Auto: no";
    public bool IsBlurry => Symptom == Games.Symptom.Blurry;
    public bool IsStutter => Symptom == Games.Symptom.Stutter;

    [RelayCommand]
    private void Pick(string fps)
    {
        int? target = fps switch { "free" => null, "custom" => Custom, _ => int.Parse(fps) };
        Change(Plan with { Target = target });
    }

    [RelayCommand]
    private void Step(string by)
    {
        Custom = Math.Clamp(Custom + int.Parse(by), MinTarget, MaxTarget);
        Change(Plan with { Target = Custom });
    }

    [RelayCommand] private void ToggleAuto() => Change(Plan with { Auto = !Plan.Auto });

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
        try
        {
            _hub.SettingsOf(_game)?.Restore();
            // While another game is open, what the driver has is for that one.
            if (DriverIsOurs) _hub.Handheld.Driver?.Restore();
            bool all = _hub.Active is not null || _hub.Handheld.Driver?.Changed != true;
            _hub.SetPlan(_game, Plan with { Driver = null });
            _say(all ? "Todo vuelve a estar como antes." : "El driver no me deja leer uno de sus ajustes. Lo intentaré otra vez al cerrar el próximo juego.");
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Refresh();
    }

    private bool DriverIsOurs => _hub.Active is null || Session is not null;

    private void Change(GamePlan plan)
    {
        try { _hub.SetPlan(_game, plan); }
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
                var missing = settings.Apply(set);
                _say(missing.Count < set.Count ? "Hecho. Lo verás la próxima vez que abras el juego." : "Esta versión del juego no tiene ese ajuste.");
            }
            else if (card.Advice.Driver is { } driver)
            {
                _hub.SetPlan(_game, Plan with { Driver = driver.Or(Plan.Driver ?? new()) });
                _say(Session is null ? "Guardado. Se activará al abrir el juego y se quitará al cerrarlo." : "Hecho. Se quitará al cerrar el juego.");
            }
            else if (card.Advice.ModId is { } mod) _showMod(mod);
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        Refresh();
    }

    /// <summary>New measurements while playing. Only the text changes, so that the cards do not move under the player's thumb.</summary>
    public void Show(LiveState live)
    {
        bool first = _stats.Frames == 0;
        _stats = live.Stats;
        Describe(live);
        if (first && live.Stats.Frames > 0) Refresh();
    }

    public void Refresh()
    {
        var history = _hub.Log.Read(_game.Profile.Id);
        if (Session is { } s)
        {
            _stats = s.Overall;
            Describe(s.State);
        }
        else if (history.Count > 0)
        {
            _stats = history[^1].Stats;
            var verdict = Diagnosis.Explain(history[^1], history);
            Headline = "Última partida";
            Display(_stats, history[^1].FinalCap, history[^1].ChosenFps, []);
            Detail = verdict.Summary;
        }
        else
        {
            HasNumbers = false;
            Headline = "Aún no lo he visto en marcha";
            Detail = "Elige los FPS, abre el juego y juega unos minutos. Yo mido mientras tanto.";
        }

        var permission = _hub.Handheld.Permission();
        AskPermission = permission != Permission.Granted;
        CanGrant = permission == Permission.Missing;
        PermissionText = permission == Permission.NeedsSignOut
            ? "Permiso concedido. Cierra la sesión de Windows y vuelve a entrar para empezar a medir."
            : "Para medir los FPS, Windows pide un permiso una sola vez. Te añade al grupo «Usuarios del registro de rendimiento», nada más.";
        ShowAdvice();
        foreach (var p in new[] { nameof(Is30), nameof(Is40), nameof(Is60), nameof(IsCustom), nameof(IsFree), nameof(Auto), nameof(AutoText), nameof(AutoShort), nameof(AdviceInGame), nameof(IsBlurry), nameof(IsStutter) })
            OnPropertyChanged(p);
    }

    private void ShowAdvice()
    {
        GameSettings? settings = null;
        IReadOnlyDictionary<Option, string> now = new Dictionary<Option, string>();
        IReadOnlyList<string> mods = [];
        DriverState driver = new();
        try
        {
            settings = _hub.SettingsOf(_game);
            now = settings?.Read() ?? now;
            mods = [.. _hub.ModsOf(_game)?.Installed().Select(m => m.ModId).OfType<string>() ?? []];
            driver = _hub.Handheld.Driver?.Read() ?? new();
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }

        // With the game closed, judge by how the driver will be once it opens.
        if (Session is null && Plan.Driver is { } planned) driver = planned.Or(driver);
        CanUndo = settings?.CanRestore == true || Plan.Driver is not null || _hub.Active is null && _hub.Handheld.Driver?.Changed == true;

        Advice.Clear();
        foreach (var a in Advisor.Advise(new(_game.Profile, _stats, driver, now, Plan.Target, _hub.Handheld.Helpers(), mods), Symptom))
            Advice.Add(new(a, Act, settings?.Where));
        NothingToAdvise = Advice.Count == 0;
    }

    private void Display(FrameStats stats, int? cap, int? wanted, IReadOnlyList<double> recent) =>
        (HasNumbers, Fps, CapText, Wanted, Recent) = (true, $"{stats.AvgFps:0}", cap is { } c ? $"límite {c}" : "sin límite", wanted, recent);

    private void Describe(LiveState live)
    {
        if (live.Stats.Frames == 0)
        {
            HasNumbers = false;
            Headline = "Midiendo…";
            Detail = live.Message.Length > 0 ? live.Message : "Vuelve al juego y dame unos segundos de partida.";
            return;
        }
        Display(live.Stats, live.Cap, live.Plan.Target, Session?.Recent(Views.Bars.Count) ?? []);
        Headline = live switch
        {
            { Cap: null } => "Sin límite",
            { Cap: { } now, Plan.Target: { } wanted } when now < wanted => $"Ajustado a {now}",
            { Cap: { } now } when live.Stats.AvgFps < now * .97 => $"No llega a {now}",
            _ => "Va estable",
        };
        Detail = live switch
        {
            { Message.Length: > 0 } => live.Message,
            { Cap: { } now, Plan.Target: { } wanted } when now < wanted => $"No aguanta {wanted} FPS, así que lo mantengo en {now} para que vaya estable. Subiré cuando pueda.",
            _ => Diagnosis.WhatLimits(live.Stats),
        };
    }
}
