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

    public ObservableCollection<ModCard> Recommended { get; } = [];
    public ObservableCollection<ModCard> Others { get; } = [];
    [ObservableProperty] public partial string Warning { get; private set; } = "";
    [ObservableProperty] public partial bool Busy { get; private set; }
    [ObservableProperty] public partial bool HasRecommended { get; private set; }
    [ObservableProperty] public partial bool HasOthers { get; private set; }
    [ObservableProperty] public partial bool Empty { get; private set; }

    /// <param name="changed">Called after installing or removing, because the advice depends on it.</param>
    public ModsModel(GameHub hub, KnownGame game, Action<string> say, Action changed) => (_hub, _game, _say, _changed) = (hub, game, say, changed);

    /// <summary>True while it looks through the disk.</summary>
    public bool Reading { get; private set; }

    private sealed record Findings(AntiCheatVerdict AntiCheat, IReadOnlyList<InstalledMod> Installed, int Damaged, IReadOnlyList<FoundMod> ByHand, IReadOnlyList<string?> Downloads, IReadOnlyList<string> Archives, string? Problem);

    // Everything slow, away from the screen: a big game and a full downloads folder take a while.
    private Findings Look()
    {
        var antiCheat = AntiCheatScan.Check(_game.Profile, null);
        IReadOnlyList<InstalledMod> installed = [];
        IReadOnlyList<FoundMod> byHand = [];
        int damaged = 0;
        string? problem = null;
        var downloads = new string?[_game.Profile.Mods.Count];
        string[] archives = [];
        try
        {
            antiCheat = AntiCheatScan.Check(_game.Profile, _game.Folder ?? _hub.ProgramFolder(_game));
            if (_hub.ModsOf(_game) is { } installer) (installed, damaged, byHand) = (installer.Installed(), installer.Damaged, installer.ByHand(_game.Profile.Mods));
            downloads = [.. DownloadFinder.Find(_hub.Handheld.Downloads, _game.Profile.Mods)];
            archives = [.. DownloadFinder.Archives(_hub.Handheld.Downloads)];
        }
        catch (Exception e) when (Trouble.Expected(e)) { problem = Trouble.Text(e); }
        return new(antiCheat, installed, damaged, byHand, downloads, archives, problem);
    }

    [RelayCommand(AllowConcurrentExecutions = true)] // or its button would lose the focus while it works
    public async Task Refresh()
    {
        int mine = ++_reading;
        Reading = true;
        var seen = await Task.Run(Look);
        if (mine != _reading) return; // a newer one is on its way
        Reading = false;

        _antiCheat = seen.AntiCheat;
        Warning = string.Join("\n\n", new[]
        {
            seen.Problem, _antiCheat.Text,
            seen.Damaged > 0 ? "Hay un mod instalado cuyo registro está dañado. Para quitarlo, repara el juego desde Steam: «Verificar integridad de los archivos»." : null,
        }.Where(t => !string.IsNullOrEmpty(t)));

        Recommended.Clear();
        Others.Clear();
        var used = new HashSet<string>();
        foreach (var (mod, archive) in _game.Profile.Mods.Zip(seen.Downloads))
        {
            if (archive is not null) used.Add(archive);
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
        foreach (var a in seen.Archives.Where(a => !used.Contains(a)).Take(8))
            Others.Add(new(this) { Name = Path.GetFileNameWithoutExtension(a), What = $"Descargado el {File.GetLastWriteTime(a):d}", Archive = a });
        HasRecommended = Recommended.Count > 0;
        HasOthers = Others.Count > 0;
        Empty = !HasRecommended && !HasOthers;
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
            var ask = string.Join(" ", await Task.Run(() => installer.Ask(_game.Profile, _antiCheat, card.Archive!, card.Info)));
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
