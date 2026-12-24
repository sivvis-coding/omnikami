using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Games;
using SoraKami.Mods;
using SoraKami.Windows;

namespace SoraKami.App.Models;

/// <summary>A mod: recommended, in the game, taken out of it, or an archive found in Downloads.</summary>
public sealed partial class ModCard(ModsModel owner) : ObservableObject
{
    public required string Name { get; init; }
    public string What { get; init; } = "";
    public string Risk { get; init; } = "";
    public bool HasRisk => Risk.Length > 0;
    public string? Url { get; init; }
    public string? Archive { get; init; }
    /// <summary>Why it seems to be for another game.</summary>
    public string? NotFor { get; init; }
    /// <summary>Which of the versions that the archive brings.</summary>
    public string? Choice { get; init; }
    public ModInfo? Info { get; init; }
    public InstalledMod? Installed { get; init; }
    /// <summary>It is in the game, and this app did not put it there.</summary>
    public FoundMod? Found { get; init; }
    /// <summary>Vortex has it, and is the one that has to take it out.</summary>
    public bool WithVortex { get; init; }
    /// <summary>It was taken out of the game, and is kept.</summary>
    public AwayMod? Away { get; init; }

    public bool CanOpen => Url is not null && Installed is null && Found is null;
    /// <summary>It can be brought from its author's page, so there is no need to go there.</summary>
    public bool CanBring => Archive is null && Info is not null && ModReleases.Has(Info) && Installed is null && Found is null && Away is null;
    /// <summary>What has been brought to install it.</summary>
    public BroughtMod? Brought { get; internal set; }
    public bool CanInstall => (Archive is not null || CanBring) && Installed is null && !WithVortex;
    public bool CanRemove => Installed is not null || Found is not null && !WithVortex;
    public bool CanGiveBack => Away is not null;
    // The name of the download is there because anything with the right files inside passes for the mod.
    public string State => Doing ?? (Installed is { Complete: false } ? "Se quedó a medias. Pulsa «Quitar» y, si lo quieres, instálalo otra vez."
        : Installed is { Lost: true } ? "Está donde el juego no lo lee. Quítalo y vuelve a instalarlo."
        : Installed is not null ? "Instalado"
        : WithVortex ? $"{(Found is null ? "Para quitar uno" : "Puesto con Vortex. Para quitarlo")}, {ModInstaller.WithVortex}"
        : Found is not null ? (Found.Vortex ? "Lo puso Vortex, que ya no está instalado." : "Puesto a mano.") + (CanInstall ? $" Si instalas el que has descargado ({Path.GetFileName(Archive)}), al quitarlo volverá este." : "")
        : Away is not null ? (Away.Complete ? $"Quitado el {Away.Taken:d} y guardado." : "Se quedó a medias. Pulsa «Devolver».") + (CanInstall ? $" También has descargado {Path.GetFileName(Archive)}." : "")
        : CanBring ? "Lo descargo yo de la página de su autor."
        : CanInstall && Info is null ? NotFor ?? "No sé para qué juego es."
        : CanInstall ? $"Descargado, listo para instalar: {Path.GetFileName(Archive)}" : "Descárgalo desde su página y vuelve aquí");
    /// <summary>What is being done with it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(State))] public partial string? Doing { get; set; }
    /// <summary>What the player has been told to think about before installing it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(InstallText))] public partial string? Asked { get; set; }
    public string InstallText => Asked is null ? "Instalar" : "Sí, instalar";
    /// <summary>The same, before taking it out.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RemoveText))] public partial string? AskedOut { get; set; }
    public string RemoveText => AskedOut is null ? "Quitar" : "Sí, quitar";

    [RelayCommand] private void Open() => owner.Open(this);
    // Concurrent, or the button would lose the focus while it works, and a second press would fall on the next one.
    [RelayCommand(AllowConcurrentExecutions = true)] private Task Install() => owner.Install(this);
    [RelayCommand(AllowConcurrentExecutions = true)] private Task Remove() => owner.Remove(this);
    [RelayCommand(AllowConcurrentExecutions = true)] private Task GiveBack() => owner.GiveBack(this);
}

public sealed partial class ModsModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly KnownGame _game;
    private readonly Action<string> _say;
    private readonly Action _changed;
    private AntiCheatVerdict _antiCheat = new(false, "");
    private int _reading, _heard;
    private Wanted _wanted, _shown;

    /// <summary>How much of what is in Downloads the player wants to see: what is known to be for this game, also what could be, or all.</summary>
    private enum Wanted { Known, Unknown, All }

    public ObservableCollection<ModCard> Recommended { get; } = [];
    public ObservableCollection<ModCard> Others { get; } = [];
    [ObservableProperty] public partial string Warning { get; private set; } = "";
    [ObservableProperty] public partial bool Busy { get; private set; }
    [ObservableProperty] public partial bool HasRecommended { get; private set; }
    [ObservableProperty] public partial bool HasOthers { get; private set; }
    [ObservableProperty] public partial bool Empty { get; private set; }
    /// <summary>It has looked once.</summary>
    [ObservableProperty] public partial bool Ready { get; private set; }
    /// <summary>The button to see more of what is in Downloads, or null if that is all.</summary>
    [ObservableProperty] public partial string? MoreText { get; private set; }

    /// <summary>What hears the player, or null where there is no place for it.</summary>
    public ListenModel? Voice { get; }
    /// <summary>The page is for listening, until there are words or the player leaves it.</summary>
    [ObservableProperty] public partial bool Hearing { get; private set; }
    [ObservableProperty] public partial bool CanAsk { get; private set; }
    /// <summary>This is the one that the player has asked for. Null if it is none of these.</summary>
    public event Action<ModCard?>? Chosen;

    /// <param name="changed">Called after installing or removing, because the advice depends on it.</param>
    public ModsModel(GameHub hub, KnownGame game, Action<string> say, Action changed, ListenModel? voice = null)
    {
        (_hub, _game, _say, _changed, Voice) = (hub, game, say, changed, voice);
        Nexus = new(hub.Handheld.Nexus, game.Profile.NexusDomain, page =>
        {
            if (_wanted == Wanted.Known) _wanted = Wanted.Unknown; // it will not be one of the recommended ones
            hub.Handheld.OpenPage(page);
            say("Descárgalo en su página con «Manual download». Al volver, pulsa «Volver a mirar en Descargas».");
        });
    }

    public NexusModel Nexus { get; }

    /// <summary>True while it looks through the disk.</summary>
    public bool Reading { get; private set; }

    private sealed record Findings(AntiCheatVerdict AntiCheat, IReadOnlyList<InstalledMod> Installed, int Damaged, IReadOnlyList<FoundMod> Found, bool Vortex, IReadOnlyList<AwayMod> Away,
        IReadOnlyList<string?> Downloads, IReadOnlyList<OtherDownload> Archives, bool Nexus, string? Problem);

    // Everything slow, away from the screen: a big game and a full downloads folder take a while.
    private Findings Look(bool others)
    {
        var antiCheat = AntiCheatScan.Check(_game.Profile, null);
        IReadOnlyList<InstalledMod> installed = [];
        IReadOnlyList<FoundMod> found = [];
        IReadOnlyList<AwayMod> away = [];
        int damaged = 0;
        string? problem = null;
        bool nexus = false;
        var downloads = new string?[_game.Profile.Mods.Count];
        IReadOnlyList<OtherDownload> archives = [];
        try
        {
            var program = _hub.ProgramFolder(_game);
            antiCheat = AntiCheatScan.Check(_game.Profile, _game.Folder ?? program);
            if (_hub.ModsOf(_game) is { } installer) (installed, damaged, away, found) = (installer.Installed(), installer.Damaged, installer.Away(), installer.Found(_game.Profile.Mods));
            downloads = [.. DownloadFinder.Find(_hub.Handheld.Downloads, _game.Profile.Mods)];
            if (others) archives = DownloadFinder.Others(_hub.Handheld.Downloads, _game.Profile, _hub.Games.Select(g => g.Profile), program, _game.Folder);
            nexus = !antiCheat.Blocked && Nexus.Ready;
        }
        catch (Exception e) { problem = Trouble.Text(e); } // whatever it is, or it would go on looking for ever
        return new(antiCheat, installed, damaged, found, found.Any(m => m.Vortex) && _hub.Handheld.HasVortex, away, downloads, archives, nexus, problem);
    }

    [RelayCommand(AllowConcurrentExecutions = true)] // or its button would lose the focus while it works
    public Task Refresh() => Read();

    /// <returns>How many more there are in Downloads: the ones that could be for this game, and the rest. Null if a newer look is on its way.</returns>
    private async Task<(int More, int Theirs)?> Read()
    {
        int mine = ++_reading;
        Reading = true;
        var wanted = _wanted;
        var seen = await Task.Run(() => Look(wanted != Wanted.Known));
        if (mine != _reading) return null;
        Reading = false;
        _shown = wanted;

        _antiCheat = seen.AntiCheat;
        Nexus.Shown = seen.Nexus;
        CanAsk = Voice is not null && !_antiCheat.Blocked;
        Nexus.HasPage = !seen.Nexus && !_antiCheat.Blocked && _game.Profile.NexusDomain is not null;
        Warning = string.Join("\n\n", new[]
        {
            seen.Problem, _antiCheat.Text,
            seen.Damaged > 0 ? "Hay un mod instalado cuyo registro está dañado. Para quitarlo, repara el juego desde Steam: «Verificar integridad de los archivos»." : null,
        }.Where(t => !string.IsNullOrEmpty(t)));

        ModCard[] before = [.. Recommended];
        Recommended.Clear();
        Others.Clear();
        foreach (var (mod, archive) in _game.Profile.Mods.Zip(seen.Downloads))
        {
            var (installed, found) = (seen.Installed.FirstOrDefault(i => i.ModId == mod.Id), seen.Found.FirstOrDefault(m => m.Mod == mod));
            Recommended.Add(new(this)
            {
                Name = mod.Name, What = mod.What, Url = mod.Url, Archive = archive, Info = mod,
                Risk = string.Join(" ", new[] { mod.TestedWith is { } v ? $"Probado con la versión {v}." : null, mod.Risk }.OfType<string>()),
                Installed = installed, Found = found, WithVortex = seen.Vortex && found?.Vortex == true,
                Away = installed is null && found is null ? seen.Away.FirstOrDefault(m => m.ModId == mod.Id) : null,
            });
            if (Recommended[^1] is { CanBring: true } now && before.FirstOrDefault(c => c.Info == mod && c.CanBring) is { } old) (now.Doing, now.Brought, now.Asked) = (old.Doing, old.Brought, old.Asked);
        }
        foreach (var i in seen.Installed.Where(i => _game.Profile.Mods.All(m => m.Id != i.ModId)))
            Others.Add(new(this) { Name = i.Name, What = $"{Count(i.Files)}, instalado el {i.Installed:d}", Installed = i });
        var unknown = seen.Found.Where(m => m.Mod is null).ToLookup(m => m.Vortex && seen.Vortex);
        foreach (var m in unknown[false])
            Others.Add(new(this) { Name = m.Name, What = $"{Count(m.Files)}{(m.Place.Length > 0 ? $" en {m.Place}" : ", junto al programa del juego")}", Found = m });
        // There may be a hundred, and nothing to do with them here.
        if (unknown[true].Select(m => m.Name).ToArray() is { Length: > 0 } names)
            Others.Add(new(this) { Name = "Puestos con Vortex", What = string.Join(", ", names.Take(8)) + (names.Length > 8 ? $" y {names.Length - 8} más" : ""), WithVortex = true });
        foreach (var m in seen.Away.Except(Recommended.Select(c => c.Away)).OfType<AwayMod>()) Others.Add(new(this) { Name = m.Name, What = Count(m.Files), Away = m });
        OtherDownload[] theirs = [.. seen.Archives.Where(a => a.NotFor is not null)], more = [.. seen.Archives.Except(theirs)];
        var versions = seen.Archives.CountBy(a => a.Path).ToDictionary();
        foreach (var a in wanted == Wanted.All ? more.Concat(theirs) : more)
        {
            var date = $"{File.GetLastWriteTime(a.Path):d}";
            Others.Add(new(this)
            {
                Name = DownloadFinder.NameOf(Path.GetFileNameWithoutExtension(a.Path)) + (a.Choice is { Length: > 0 } choice ? $" · {choice}" : ""),
                What = a.Mod is { } mod ? $"Es {mod.Name}, descargado el {date}. Hay otro más reciente."
                    : $"Descargado el {date}{(a.Choice is null ? "" : $". Trae {versions[a.Path]} versiones: elige solo una.")}",
                Archive = a.Path, Info = a.Mod, Choice = a.Choice, NotFor = a.NotFor is { } why ? $"Parece de otro juego. {why}" : null,
            });
        }
        (more, theirs) = ([.. more.DistinctBy(a => a.Path)], [.. theirs.DistinctBy(a => a.Path)]);
        MoreText = wanted == Wanted.Known ? "Buscar otro archivo en Descargas" : wanted == Wanted.All || theirs.Length == 0 ? null
            : theirs.Length == 1 ? "Ver también 1 que parece de otro juego" : $"Ver también {theirs.Length} que parecen de otros juegos";
        HasRecommended = Recommended.Count > 0;
        HasOthers = Others.Count > 0;
        Empty = !HasRecommended && !HasOthers;
        Ready = true;
        return (more.Length, theirs.Length);
    }

    private static string Count<T>(IReadOnlyList<T> files) => files.Count == 1 ? "1 fichero" : $"{files.Count} ficheros";

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task More()
    {
        _wanted = _shown == Wanted.Known ? Wanted.Unknown : Wanted.All; // from what is on the screen
        if (await Read() is not var (more, theirs)) return;
        _say(_wanted == Wanted.All && theirs > 0 ? theirs == 1 ? "El último parece de otro juego. Míralo bien antes de instalarlo." : "Los últimos parecen de otros juegos. Míralos bien antes de instalarlos."
            : more == 1 ? "He encontrado 1 archivo más." : more > 0 ? $"He encontrado {more} archivos más."
            : theirs == 0 ? "No hay más mods en Descargas." : theirs == 1 ? "Solo hay 1, y parece de otro juego." : $"Solo hay {theirs}, y parecen de otros juegos.");
    }

    /// <summary>
    /// Listens to which mod the player wants. A recommended one is brought, but talking puts nothing in the game: that takes a button. For
    /// any other it goes to where they can be looked for.
    /// </summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task Ask()
    {
        if (Hearing) { Voice!.PressFirst(); return; }
        if (!CanAsk || Busy) return;
        Hearing = true;
        int mine = ++_heard;
        string? words;
        try { words = await Voice!.Listen("¿Qué mod quieres?", Recommended.FirstOrDefault(c => c.CanInstall) is { } one ? $"Di su nombre. Por ejemplo, «{one.Name}»." : "Di su nombre.", TimeSpan.FromSeconds(1.3)); }
        finally
        {
            Voice!.Free(); // this window may stay open for hours, and what understands speech takes a lot of memory
            if (mine == _heard) Hearing = false;
        }
        if (words is null || mine != _heard) return;
        if (ModWish.Of(words) is not { } wish) _say($"He entendido «{words}». Dime solo el nombre del mod que quieres poner.");
        else if (ModWish.Among(_game.Profile.Mods, wish) is { } mod && Recommended.FirstOrDefault(c => c.Info == mod) is { } card)
        {
            Chosen?.Invoke(card);
            if (card.CanGiveBack) _say($"{card.Name} lo quitaste, y está guardado. Pulsa «Devolver».");
            else if (card.Found is not null || card.Installed is { Complete: true, Lost: false }) _say($"{card.Name} ya está en el juego.");
            else if (card.CanInstall) await Install(card, spoken: true);
            else _say(card.CanOpen ? $"{card.Name} solo se puede descargar en su página. Pulsa «Abrir página»." : $"{card.Name}: {card.State}");
        }
        else
        {
            if (_wanted == Wanted.Known) _wanted = Wanted.Unknown; // if they download it, it will not be one of the recommended ones
            Nexus.Text = wish;
            Chosen?.Invoke(null);
            _say($"«{wish}» no está entre los recomendados. " + (Nexus.Shown ? "Pulsa «Buscar» y lo busco en Nexus." : Nexus.HasPage ? "Pulsa «Ver mods en Nexus» y búscalo allí."
                : "Si lo descargas tú, pulsa después «Volver a mirar en Descargas»."));
        }
    }

    /// <summary>The player has gone to something else: what was being said is for nobody.</summary>
    /// <returns>False if nobody was being heard.</returns>
    public bool StopHearing()
    {
        if (!Hearing) return false;
        _heard++;
        return !(Hearing = false);
    }

    internal void Open(ModCard card)
    {
        _hub.Handheld.OpenPage(card.Url!);
        _say("Descarga el archivo y vuelve aquí: lo encontraré en Descargas.");
    }

    /// <param name="spoken">It has been asked for out loud, so it always ends in a question.</param>
    internal Task Install(ModCard card, bool spoken = false) => Change(async mods =>
    {
        if (card.CanBring && !File.Exists(card.Brought?.Archive))
        {
            // Better to know now than after the download.
            mods.NotWhilePlaying();
            if (_antiCheat.Blocked) throw new ModException(_antiCheat.Text);
            // The player may look again meanwhile, and then the card is another one.
            var (first, mod) = (card, card.Info!);
            ModCard Now() => Recommended.FirstOrDefault(c => c.Info == mod) ?? first;
            var progress = new Progress<double>(p => { if (Now() is { Doing: not null } now) now.Doing = $"Descargando… {p:0 %}"; });
            card.Doing = "Descargando…";
            try
            {
                var brought = await Task.Run(() => _hub.Handheld.Releases.Bring(mod, ((IProgress<double>)progress).Report));
                (card = Now()).Brought = brought;
            }
            finally { Now().Doing = null; }
            if (!card.CanInstall) return null; // it has got into the game by another way
        }
        var archive = card.Archive ?? card.Brought!.Archive;
        var ask = string.Join(" ", new[] { card.NotFor, card.Brought is { } b ? $"He descargado {card.Name} {b.From}." : null }.OfType<string>()
            .Concat(await Task.Run(() => mods.Ask(_game.Profile, _antiCheat, archive, card.Info, card.Choice))));
        if (spoken && ask.Length == 0) ask = $"¿Instalo {card.Name}?";
        if (ask.Length > 0 && (spoken || ask != card.Asked))
        {
            card.Asked = ask;
            _say($"{ask} Pulsa otra vez para instalarlo.");
            return null;
        }
        _say($"Instalando {card.Name}…");
        var temp = Path.Combine(_hub.Handheld.DataFolder, "unpack", Guid.NewGuid().ToString("N"));
        try
        {
            var done = await Task.Run(() =>
            {
                ModArchive.Extract(archive, temp);
                return mods.Install(card.Name, temp, card.Info?.Into ?? "", card.Info?.Rename, card.Info?.Id, card.Choice);
            });
            _wanted = Wanted.Known; // it has been found
            if (card.Brought is not null) _hub.Handheld.Releases.Tidy(card.Info!);
            return string.Join(" ", new[]
            {
                $"{card.Name} instalado.", card.Info?.AfterInstall,
                done.Skipped is { Count: > 0 } s ? $"No he copiado {string.Join(", ", s.Take(3))}{(s.Count > 3 ? $" y {s.Count - 3} más" : "")}: no pongo programas ni ajustes del motor." : null,
            }.OfType<string>());
        }
        finally { try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (Exception e) when (Trouble.Expected(e)) { } }
    });

    internal Task Remove(ModCard card) => Change(async mods =>
    {
        if (card.Installed is { } installed)
        {
            var kept = await Task.Run(() => mods.Uninstall(installed.Id));
            return kept.Count == 0 ? $"{card.Name} quitado. El juego está como antes."
                : $"{card.Name} quitado, menos {string.Join(", ", kept)}: ha cambiado desde que lo instalé, quizá por una actualización.";
        }
        var ask = await Task.Run(() => mods.AskOut(card.Found!));
        if (ask != card.AskedOut)
        {
            card.AskedOut = ask;
            _say($"{ask} Pulsa otra vez para quitarlo.");
            return null;
        }
        await Task.Run(() => mods.TakeOut(card.Found!));
        return $"{card.Name} quitado y guardado. Con «Devolver» vuelve al juego.";
    });

    internal Task GiveBack(ModCard card) => Change(async mods =>
    {
        await Task.Run(() => mods.GiveBack(card.Away!.Id));
        return $"{card.Name} vuelve a estar en el juego.";
    });

    /// <summary>One at a time, and then looks again.</summary>
    /// <param name="what">Returns what to tell the player, or null if there was only something to ask.</param>
    private async Task Change(Func<ModInstaller, Task<string?>> what)
    {
        if (Busy)
        {
            if (Recommended.Any(c => c.Doing is not null)) _say("Espera a que termine la descarga.");
            return;
        }
        Busy = true;
        try
        {
            if (await what(_hub.ModsOf(_game) ?? throw new ModException("Abre el juego una vez para que sepa dónde está.")) is not { } done) return;
            _say(done);
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        finally { Busy = false; }
        await Refresh();
        _changed();
    }
}
