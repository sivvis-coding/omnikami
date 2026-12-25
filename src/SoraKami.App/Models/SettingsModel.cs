using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Mods;
using SoraKami.Windows;

namespace SoraKami.App.Models;

public sealed record ProgramTile(Program Program)
{
    public string Name => Path.GetFileNameWithoutExtension(GameWatcher.FileName(Program.Path));
    public string Where => Program.Path;
}

/// <summary>How SoraKami itself is, and what is done once in a while. What is done every day is in the list of games.</summary>
public sealed partial class SettingsModel(GameHub hub, Action<KnownGame> open, Action openReports, Action<Action> onScreen) : ObservableObject
{
    public string VersionText => $"SoraKami {Facts.Version}";
    [ObservableProperty] public partial IReadOnlyList<ProgramTile> Programs { get; private set; } = [];
    [ObservableProperty] public partial bool Choosing { get; private set; }
    /// <summary>How the last thing that was pressed has gone.</summary>
    [ObservableProperty] public partial string Problems { get; private set; } = "";
    /// <summary>Says how many there are, or nothing if there are none.</summary>
    [ObservableProperty] public partial string ReportsText { get; private set; } = "";
    [RelayCommand] private void OpenReports() => openReports();

    public void Refresh() => ReportsText = hub.Reports.Pending().Count is > 0 and var noted ? $"Ver los apuntados: {noted}" : "";
    /// <summary>As it is when the player comes in.</summary>
    public void StartOver() { Refresh(); (Choosing, AsksAge, AsksKey, Problems) = (false, false, false, ""); }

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
        open(game);
    }

    /// <summary>Asking Windows takes a moment: not until it is on the screen.</summary>
    public bool Starts => _starts ??= hub.Handheld.OpensWithWindows();
    private bool? _starts;
    public string StartText => $"Arrancar con Windows: {(Starts ? "sí" : "no")}";
    /// <summary>There is something else to do, and only the player can.</summary>
    public bool StartsLate => Starts && hub.Handheld.HasXboxMode && !hub.StartedInXboxMode;
    public bool StartsInXboxMode => Starts && hub.Handheld.HasXboxMode && hub.StartedInXboxMode;
    [RelayCommand]
    private async Task ToggleStart()
    {
        bool on = !Starts;
        Problems = "";
        try
        {
            await hub.Handheld.OpenWithWindows(on);
            _starts = null;
            if (!Starts) hub.StartedInXboxMode = false; // the next time it has to be seen again
            if (!on && Starts) Problems = "Windows no ha dado permiso, así que SoraKami seguirá arrancando solo. Prueba otra vez.";
            else if (StartsLate) Problems = "Si tu consola enciende en el modo Xbox, falta un paso: Windows no abre nada hasta que entras en el escritorio. Pulsa «Arrancar también en el modo Xbox».";
        }
        catch (Exception e) when (Trouble.Expected(e)) { _starts = null; Problems = Trouble.Text(e); }
        SayStart();
    }
    private void SayStart() { foreach (var what in new[] { nameof(StartText), nameof(Starts), nameof(StartsLate), nameof(StartsInXboxMode) }) OnPropertyChanged(what); }

    public string CallText => TextOf(CallFor.Open, "Llamarme jugando");
    public string TalkText => TextOf(CallFor.Talk, "Hablarme jugando");
    /// <summary>In Xbox mode those two are also the Xbox button for the game.</summary>
    public bool CallsXboxToo => hub.Handheld.HasXboxMode && IsXbox(hub.Calls.Open);
    private static bool IsXbox(Call call) => (call.Buttons & (Call.View | Call.Menu)) == (Call.View | Call.Menu);
    public string RecommendedText => $"Cambiar a {CallNames.Of(Calls.Default.Open)}";
    [RelayCommand] private void UseRecommended() { StopLearning(); Learned(CallFor.Open, Calls.Default.Open, Chosen.Fine); }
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
    private void SayCalls() { foreach (var what in new[] { nameof(CallText), nameof(TalkText), nameof(CanForgetTalk), nameof(CallsXboxToo) }) OnPropertyChanged(what); }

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
        else Keep(calls, IsXbox(call) && hub.Handheld.HasXboxMode
            ? $"Guardado: {name}. Pero en el modo Xbox, Vista + Menú también hace de botón Xbox para el juego, y puede abrirse Steam a la vez que yo."
            : $"Guardado: {(call.Key == 0 ? "mantén" : "pulsa")} {name} y {(what == CallFor.Talk ? "te escucho" : "vendré")}.");
    }

    private void Keep(Calls calls, string said)
    {
        try { hub.Calls = calls; Problems = said; }
        catch (Exception e) when (Trouble.Expected(e)) { Problems = Trouble.Text(e); }
        SayCalls();
        if (HeardText.Length > 0) SayHeard();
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

    public bool FromGameBar => _fromGameBar ??= hub.Handheld.OpensFromGameBar;
    private bool? _fromGameBar;
    public string GameBarText => $"Abrirme desde Game Bar: {(FromGameBar ? "sí" : "no")}";
    [RelayCommand]
    private void ToggleGameBar()
    {
        try
        {
            hub.Handheld.OpensFromGameBar = !FromGameBar;
            Problems = FromGameBar ? "Hecho: ya no me abrirá." : "Hecho. En Game Bar, elige el widget de SoraKami y pulsa «Abrir SoraKami».";
        }
        catch (Exception e) when (Trouble.Expected(e)) { Problems = Trouble.Text(e); }
        _fromGameBar = null;
        OnPropertyChanged(nameof(FromGameBar));
        OnPropertyChanged(nameof(GameBarText));
    }

    public bool AdultMods => hub.AdultMods;
    public string AdultText => $"Enseñar mods para adultos: {(AdultMods ? "sí" : "no")}";
    /// <summary>They have to say that they are of age first.</summary>
    [ObservableProperty] public partial bool AsksAge { get; private set; }
    [RelayCommand] private void ToggleAdult() { if (AdultMods) SetAdult(false); else (AsksAge, Problems) = (true, ""); }
    [RelayCommand] private void LeaveAge() => AsksAge = false;
    [RelayCommand] private void OfAge() { AsksAge = false; SetAdult(true); }
    private void SetAdult(bool on)
    {
        try
        {
            hub.AdultMods = on;
            Problems = on ? "Hecho. Para descargarlos, su página puede pedirte entrar con tu cuenta de Nexus y tenerlos activados allí." : "Hecho: ya no salen.";
        }
        catch (Exception e) when (Trouble.Expected(e)) { Problems = Trouble.Text(e); }
        OnPropertyChanged(nameof(AdultMods));
        OnPropertyChanged(nameof(AdultText));
    }

    /// <summary>With the player's own account, which has to be Premium, the mods of Nexus are downloaded from here.</summary>
    public bool HasNexus => hub.Handheld.NexusKey.IsHere;
    public string NexusText => HasNexus ? "Desconectar mi cuenta de Nexus" : "Conectar mi cuenta Premium";
    /// <summary>They have gone for the key.</summary>
    [ObservableProperty] public partial bool AsksKey { get; private set; }
    /// <summary>What was copied last, or null.</summary>
    internal Func<Task<string?>> Copied { get; set; } = () => Task.FromResult<string?>(null);
    private bool _asking;

    [RelayCommand]
    private void ToggleNexus()
    {
        try
        {
            if (HasNexus) { hub.Handheld.NexusKey.Forget(); Problems = "Hecho: he borrado la clave. Los mods se descargan otra vez en la página de Nexus."; }
            else
            {
                hub.Handheld.OpenPage(NexusAccount.KeyPage);
                (AsksKey, Problems) = (true, "En la página que se ha abierto, baja hasta «Personal API Key», créala y cópiala. Después vuelve aquí y pulsa «Pegar la clave».");
            }
        }
        catch (Exception e) when (Trouble.Expected(e)) { Problems = Trouble.Text(e); }
        SayNexus();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PasteKey()
    {
        if (_asking) return;
        _asking = true;
        try
        {
            if ((await Copied())?.Trim() is not { } key || !NexusKey.Looks(key)) { Problems = "Lo último que has copiado no es una clave de Nexus. Cópiala entera y prueba otra vez."; return; }
            Problems = "Preguntando a Nexus…";
            if (await Task.Run(() => hub.Handheld.NexusAccount.IsPremium(key)))
            {
                hub.Handheld.NexusKey.Keep(key);
                (AsksKey, Problems) = (false, "Conectada. Ahora «Instalar» descarga el mod y lo pone en el juego, sin abrir la página.");
            }
            else Problems = "Esa cuenta no es Premium, y Nexus solo deja descargar desde aquí con Premium. No he guardado la clave.";
        }
        catch (Exception e) when (Trouble.Expected(e)) { Problems = Trouble.Text(e); }
        finally { _asking = false; SayNexus(); }
    }
    private void SayNexus() { OnPropertyChanged(nameof(HasNexus)); OnPropertyChanged(nameof(NexusText)); }

    /// <summary>Says when Windows opened it, or nothing if it was the player. Without it nobody could tell whether it works in Xbox mode, which has no clock to look by.</summary>
    [ObservableProperty] public partial string AloneText { get; private set; } = "";
    /// <returns>What to say on the screen, or nothing if the icon by the clock says it already: in Xbox mode there is none.</returns>
    public string? OpenedAlone(DateTime when)
    {
        bool xbox = hub.Handheld.InXboxMode;
        AloneText = $"Windows ha abierto SoraKami a las {when:HH:mm}{(xbox ? ", en el modo Xbox" : "")}.";
        if (!xbox) return null;
        SayHeard();
        try { hub.StartedInXboxMode = true; }
        catch (Exception e) when (Trouble.Expected(e)) { } // it only means that the button stays
        SayStart();
        var call = hub.Calls.Open;
        return $"SoraKami está listo. {(call.Key == 0 ? "Mantén" : "Pulsa")} {CallNames.Of(call)} para llamarme.";
    }

    /// <summary>
    /// How far a call gets in Xbox mode: whether the buttons arrive, whether they are the ones of the call, and whether Windows lets it
    /// come to the front. There is nowhere else to see it, and each one has another way out.
    /// </summary>
    [ObservableProperty] public partial string HeardText { get; private set; } = "";
    private (DateTime When, bool Front)? _came;
    /// <summary>Some button of the gamepad has arrived while something else was in front. Read from another thread.</summary>
    public bool HearsOutside { get => _hears; set { _hears = value; SayHeard(); } }
    private volatile bool _hears;
    /// <param name="front">It is where the player sees it, and has the controls.</param>
    public void Came(DateTime when, bool front) { _came = (when, front); SayHeard(); }
    private void SayHeard()
    {
        if (!hub.Handheld.InXboxMode) return;
        HeardText = _came switch
        {
            { Front: true } it => $"Me has llamado a las {it.When:HH:mm} y he venido.",
            { } it => $"Me has llamado a las {it.When:HH:mm}, pero Windows no me ha dejado ponerme delante.",
            _ when HearsOutside => $"Los botones del mando me llegan, pero aún no me has llamado con {CallNames.Of(hub.Calls.Open)}.",
            _ => "Con otra cosa delante, aún no me ha llegado ningún botón del mando.",
        };
    }

    public event Action? QuitAsked;
    [RelayCommand] public void Quit() => QuitAsked?.Invoke();

    public void StopChoosing() => Choosing = false;
}
