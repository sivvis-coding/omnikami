using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Games;
using OmniKami.Mods;
using OmniKami.Windows;

namespace OmniKami.App.Models;

/// <summary>A mod: recommended, installed, or an archive found in Downloads.</summary>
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
    public ModInfo? Info { get; init; }
    public InstalledMod? Installed { get; init; }
    /// <summary>Where the player put it without this app, to be able to take it out.</summary>
    public string? Folder { get; init; }

    public bool CanOpen => Url is not null && Installed is null && Folder is null;
    public bool CanInstall => Archive is not null && Installed is null;
    public bool CanRemove => Installed is not null;
    public bool CanOpenFolder => Folder is not null && Installed is null;
    // The name of the download is there because anything with the right files inside passes for the mod.
    public string State => Installed is { Complete: false } ? "Se quedó a medias. Quítalo y vuelve a instalarlo."
        : Installed is not null ? "Instalado"
        : CanOpenFolder && CanInstall ? $"Ya lo tienes, puesto a mano. Si instalas el que has descargado ({Path.GetFileName(Archive)}), al quitarlo volverá el tuyo."
        : CanOpenFolder ? "Puesto a mano. No sé qué había antes, así que solo puedes quitarlo tú."
        : CanInstall && Info is null ? NotFor ?? "No sé para qué juego es."
        : CanInstall ? $"Descargado, listo para instalar: {Path.GetFileName(Archive)}" : "Descárgalo desde su página y vuelve aquí";
    /// <summary>What the player has been told to think about before installing it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(InstallText))] public partial string? Asked { get; set; }
    public string InstallText => Asked is null ? "Instalar" : "Sí, instalar";

    [RelayCommand] private void Open() => owner.Open(this);
    [RelayCommand] private void OpenFolder() => owner.OpenFolder(this);
    // Concurrent, or the button would lose the focus while it works, and a second press would fall on the next one.
    [RelayCommand(AllowConcurrentExecutions = true)] private Task Install() => owner.Install(this);
    [RelayCommand(AllowConcurrentExecutions = true)] private Task Remove() => owner.Remove(this);
}

public sealed partial class ModsModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly KnownGame _game;
    private readonly Action<string> _say;
    private readonly Action _changed;
    private AntiCheatVerdict _antiCheat = new(false, "");
    private int _reading;
    private Wanted _wanted;

    /// <summary>How much of what is in Downloads the player wants to see: what is known to be for this game, also what could be, or all.</summary>
    private enum Wanted { Known, Unknown, All }

    public ObservableCollection<ModCard> Recommended { get; } = [];
    public ObservableCollection<ModCard> Others { get; } = [];
    [ObservableProperty] public partial string Warning { get; private set; } = "";
    [ObservableProperty] public partial bool Busy { get; private set; }
    [ObservableProperty] public partial bool HasRecommended { get; private set; }
    [ObservableProperty] public partial bool HasOthers { get; private set; }
    [ObservableProperty] public partial bool Empty { get; private set; }
    /// <summary>The button to see more of what is in Downloads, or null if that is all.</summary>
    [ObservableProperty] public partial string? MoreText { get; private set; }

    /// <param name="changed">Called after installing or removing, because the advice depends on it.</param>
    public ModsModel(GameHub hub, KnownGame game, Action<string> say, Action changed) => (_hub, _game, _say, _changed) = (hub, game, say, changed);

    /// <summary>True while it looks through the disk.</summary>
    public bool Reading { get; private set; }

    private sealed record Findings(AntiCheatVerdict AntiCheat, IReadOnlyList<InstalledMod> Installed, int Damaged, IReadOnlyList<FoundMod> ByHand, IReadOnlyList<string?> Downloads, IReadOnlyList<OtherDownload> Archives, string? Problem);

    // Everything slow, away from the screen: a big game and a full downloads folder take a while.
    private Findings Look(bool others)
    {
        var antiCheat = AntiCheatScan.Check(_game.Profile, null);
        IReadOnlyList<InstalledMod> installed = [];
        IReadOnlyList<FoundMod> byHand = [];
        int damaged = 0;
        string? problem = null;
        var downloads = new string?[_game.Profile.Mods.Count];
        IReadOnlyList<OtherDownload> archives = [];
        try
        {
            var program = _hub.ProgramFolder(_game);
            antiCheat = AntiCheatScan.Check(_game.Profile, _game.Folder ?? program);
            if (_hub.ModsOf(_game) is { } installer) (installed, damaged, byHand) = (installer.Installed(), installer.Damaged, installer.ByHand(_game.Profile.Mods));
            downloads = [.. DownloadFinder.Find(_hub.Handheld.Downloads, _game.Profile.Mods)];
            if (others) archives = DownloadFinder.Others(_hub.Handheld.Downloads, _game.Profile, _hub.Games.Select(g => g.Profile), program, _game.Folder);
        }
        catch (Exception e) when (Trouble.Expected(e)) { problem = Trouble.Text(e); }
        return new(antiCheat, installed, damaged, byHand, downloads, archives, problem);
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

        _antiCheat = seen.AntiCheat;
        Warning = string.Join("\n\n", new[]
        {
            seen.Problem, _antiCheat.Text,
            seen.Damaged > 0 ? "Hay un mod instalado cuyo registro está dañado. Para quitarlo, repara el juego desde Steam: «Verificar integridad de los archivos»." : null,
        }.Where(t => !string.IsNullOrEmpty(t)));

        Recommended.Clear();
        Others.Clear();
        foreach (var (mod, archive) in _game.Profile.Mods.Zip(seen.Downloads))
        {
            Recommended.Add(new(this)
            {
                Name = mod.Name, What = mod.What, Url = mod.Url, Archive = archive, Info = mod,
                Risk = string.Join(" ", new[] { mod.TestedWith is { } v ? $"Probado con la versión {v}." : null, mod.Risk }.OfType<string>()),
                Installed = seen.Installed.FirstOrDefault(i => i.ModId == mod.Id),
                Folder = seen.ByHand.FirstOrDefault(m => m.Mod == mod)?.Folder,
            });
        }
        foreach (var i in seen.Installed.Where(i => _game.Profile.Mods.All(m => m.Id != i.ModId)))
            Others.Add(new(this) { Name = i.Name, What = $"{i.Files.Count} ficheros, instalado el {i.Installed:d}", Installed = i });
        if (seen.ByHand.FirstOrDefault(m => m.Mod is null) is { } unknown)
        {
            var names = unknown.Files.Select(Path.GetFileName).ToArray();
            Others.Add(new(this) { Name = "Otros mods", What = string.Join(", ", names.Take(6)) + (names.Length > 6 ? $" y {names.Length - 6} más" : ""), Folder = unknown.Folder });
        }
        OtherDownload[] theirs = [.. seen.Archives.Where(a => a.NotFor is not null)], more = [.. seen.Archives.Except(theirs)];
        foreach (var a in wanted == Wanted.All ? more.Concat(theirs) : more)
        {
            var date = $"{File.GetLastWriteTime(a.Path):d}";
            Others.Add(new(this)
            {
                Name = Path.GetFileNameWithoutExtension(a.Path), What = a.Mod is { } mod ? $"Es {mod.Name}, descargado el {date}. Hay otro más reciente." : $"Descargado el {date}",
                Archive = a.Path, Info = a.Mod, NotFor = a.NotFor is { } why ? $"Parece de otro juego. {why}" : null,
            });
        }
        MoreText = wanted == Wanted.Known ? "Buscar otro archivo en Descargas" : wanted == Wanted.All || theirs.Length == 0 ? null
            : theirs.Length == 1 ? "Ver también 1 que parece de otro juego" : $"Ver también {theirs.Length} que parecen de otros juegos";
        HasRecommended = Recommended.Count > 0;
        HasOthers = Others.Count > 0;
        Empty = !HasRecommended && !HasOthers;
        return (more.Length, theirs.Length);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task More()
    {
        _wanted = _wanted == Wanted.Known ? Wanted.Unknown : Wanted.All;
        if (await Read() is not var (more, theirs)) return;
        _say(_wanted == Wanted.All ? theirs == 1 ? "El último parece de otro juego. Míralo bien antes de instalarlo." : "Los últimos parecen de otros juegos. Míralos bien antes de instalarlos."
            : more == 1 ? "He encontrado 1 archivo más." : more > 0 ? $"He encontrado {more} archivos más."
            : theirs == 0 ? "No hay más mods en Descargas." : theirs == 1 ? "Solo hay 1, y parece de otro juego." : $"Solo hay {theirs}, y parecen de otros juegos.");
    }

    internal void Open(ModCard card)
    {
        _hub.Handheld.OpenPage(card.Url!);
        _say("Descarga el archivo y vuelve aquí: lo encontraré en Descargas.");
    }

    internal void OpenFolder(ModCard card)
    {
        _hub.Handheld.OpenFolder(card.Folder!);
        _say("Borra sus ficheros con el juego cerrado y vuelve aquí.");
    }

    internal async Task Install(ModCard card)
    {
        if (Busy) return;
        Busy = true;
        var temp = Path.Combine(_hub.Handheld.DataFolder, "unpack", Guid.NewGuid().ToString("N"));
        try
        {
            var installer = _hub.ModsOf(_game) ?? throw new ModException("Abre el juego una vez para que sepa dónde está.");
            var ask = string.Join(" ", new[] { card.NotFor }.OfType<string>().Concat(await Task.Run(() => installer.Ask(_game.Profile, _antiCheat, card.Archive!, card.Info))));
            if (ask.Length > 0 && ask != card.Asked)
            {
                card.Asked = ask;
                _say($"{ask} Pulsa otra vez para instalarlo.");
                return;
            }
            _say($"Instalando {card.Name}…");
            var done = await Task.Run(() =>
            {
                ModArchive.Extract(card.Archive!, temp);
                return installer.Install(card.Name, temp, card.Info?.Into ?? "", card.Info?.Rename, card.Info?.Id);
            });
            var skipped = done.Skipped is { Count: > 0 } s ? $" Traía {s.Count} programas que no he copiado." : "";
            _say($"{card.Name} instalado. {card.Info?.AfterInstall}{skipped}".Trim());
            _wanted = Wanted.Known; // it has been found
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (Exception e) when (Trouble.Expected(e)) { }
            Busy = false;
        }
        await Refresh();
        _changed();
    }

    internal async Task Remove(ModCard card)
    {
        if (Busy) return;
        Busy = true;
        try
        {
            var installer = _hub.ModsOf(_game) ?? throw new ModException("No encuentro la carpeta del juego.");
            var kept = await Task.Run(() => installer.Uninstall(card.Installed!.Id));
            _say(kept.Count == 0 ? $"{card.Name} quitado. El juego está como antes."
                : $"{card.Name} quitado, menos {string.Join(", ", kept)}: ha cambiado desde que lo instalé, quizá por una actualización.");
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        finally { Busy = false; }
        await Refresh();
        _changed();
    }
}
