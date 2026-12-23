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
    /// <summary>The player put it there without this app.</summary>
    public bool ByHand { get; init; }
    public bool Present => Installed is not null || ByHand;

    public bool CanOpen => Url is not null && !Present;
    public bool CanInstall => Archive is not null && Installed is null;
    public bool CanRemove => Installed is not null;
    public string State => ByHand && Installed is null
        ? CanInstall ? "Ya lo tienes, puesto a mano. Si instalas el que has descargado, al quitarlo volverá el tuyo." : "Puesto a mano. Lo tengo en cuenta, pero no lo quito: no sé qué había antes."
        : Installed is { Complete: false } ? "Se quedó a medias. Quítalo y vuelve a instalarlo." : Installed is not null ? "Instalado" : Archive is not null ? "Descargado, listo para instalar" : "Descárgalo desde su página y vuelve aquí";
    [ObservableProperty] public partial string InstallText { get; set; } = "Instalar";

    [RelayCommand] private void Open() => owner.Open(this);
    [RelayCommand] private Task Install() => owner.Install(this);
    [RelayCommand] private Task Remove() => owner.Remove(this);
}

public sealed partial class ModsModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly KnownGame _game;
    private readonly Action<string> _say;
    private readonly Action _changed;
    private string? _confirmed;
    private int _reading;
    private IReadOnlyList<string> _unknown = [];

    public ObservableCollection<ModCard> Recommended { get; } = [];
    public ObservableCollection<ModCard> Others { get; } = [];
    [ObservableProperty] public partial string Warning { get; private set; } = "";
    [ObservableProperty] public partial bool Busy { get; private set; }
    [ObservableProperty] public partial bool HasRecommended { get; private set; }
    [ObservableProperty] public partial bool HasOthers { get; private set; }
    [ObservableProperty] public partial bool Empty { get; private set; }
    public bool Blocked { get; private set; }

    /// <param name="changed">Called after installing or removing, because the advice depends on it.</param>
    public ModsModel(GameHub hub, KnownGame game, Action<string> say, Action changed) => (_hub, _game, _say, _changed) = (hub, game, say, changed);

    /// <summary>True while it looks through the disk.</summary>
    public bool Reading { get; private set; }

    private sealed record Findings(string? AntiCheat, IReadOnlyList<InstalledMod> Installed, int Damaged, IReadOnlyList<FoundMod> ByHand, IReadOnlyList<string?> Downloads, IReadOnlyList<string> Archives, string? Problem);

    // Everything slow, away from the screen: a big game and a full downloads folder take a while.
    private Findings Look()
    {
        string? antiCheat = null, problem = null;
        IReadOnlyList<InstalledMod> installed = [];
        IReadOnlyList<FoundMod> byHand = [];
        int damaged = 0;
        var downloads = new string?[_game.Profile.Mods.Count];
        string[] archives = [];
        try
        {
            antiCheat = (_game.Folder ?? _hub.ProgramFolder(_game)) is { } folder ? AntiCheatScan.Find(folder) : null;
            if (_hub.ModsOf(_game) is { } installer) (installed, damaged, byHand) = (installer.Installed(), installer.Damaged, installer.ByHand(_game.Profile.Mods));
            downloads = [.. DownloadFinder.Find(_hub.Handheld.Downloads, _game.Profile.Mods)];
            archives = [.. DownloadFinder.Archives(_hub.Handheld.Downloads)];
        }
        catch (Exception e) when (Trouble.Expected(e)) { problem = Trouble.Text(e); }
        return new(antiCheat, installed, damaged, byHand, downloads, archives, problem);
    }

    [RelayCommand(AllowConcurrentExecutions = true)] // otherwise its button would lose the focus while it works
    public async Task Refresh()
    {
        int mine = ++_reading;
        Reading = true;
        var seen = await Task.Run(Look);
        if (mine != _reading) return; // a newer one is on its way
        Reading = false;

        var (found, installed) = (seen.AntiCheat, seen.Installed);
        if (seen.Problem is { } problem) _say(problem);
        else if (seen.Damaged > 0) _say("Hay un mod instalado cuyo registro está dañado. Para quitarlo, repara el juego desde Steam: «Verificar integridad de los archivos».");
        Blocked = _game.Profile.AntiCheat == AntiCheat.Present || found is not null;
        Warning = Blocked ? $"Este juego lleva {found ?? "antitrampas"}. No instalo mods: te podrían expulsar."
            : _game.Profile.AntiCheat == AntiCheat.Unknown ? "No está confirmado si este juego lleva antitrampas. Si juegas en línea, quita antes los mods." : "";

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
                Installed = installed.FirstOrDefault(i => i.ModId == mod.Id),
                ByHand = seen.ByHand.Any(m => m.ModId == mod.Id),
            });
        }
        foreach (var i in installed.Where(i => _game.Profile.Mods.All(m => m.Id != i.ModId)))
            Others.Add(new(this) { Name = i.Name, What = $"{i.Files.Count} ficheros, instalado el {i.Installed:d}", Installed = i });
        _unknown = seen.ByHand.FirstOrDefault(m => m.ModId is null)?.Files ?? [];
        if (_unknown.Count > 0)
        {
            var names = _unknown.Select(Path.GetFileName).ToArray();
            Others.Add(new(this) { Name = "Otros mods", What = string.Join(", ", names.Take(6)) + (names.Length > 6 ? $" y {names.Length - 6} más" : ""), ByHand = true });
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

    internal async Task Install(ModCard card)
    {
        if (Busy) return;
        if (Blocked) { _say(Warning); return; }
        if (_hub.IsOpen(_game)) { _say("Cierra el juego antes de instalar."); return; }
        if (_hub.ModsOf(_game) is not { } installer) { _say("Abre el juego una vez para que sepa dónde está."); return; }
        var rivals = card.Info?.ConflictsWith ?? [];
        if (Recommended.FirstOrDefault(r => r.Present && rivals.Contains(r.Info!.Id)) is { } other)
        {
            _say($"No se puede usar junto a {other.Name}. Quita ese primero.");
            return;
        }
        var taken = card.Info?.Files.FirstOrDefault(f => _unknown.Contains(Path.Combine(card.Info.Into ?? "", f), StringComparer.OrdinalIgnoreCase));
        if (taken is not null && _confirmed != card.Archive)
        {
            (_confirmed, card.InstallText) = (card.Archive, "Sí, instalar");
            _say($"Ya hay un {taken} de otro mod que pusiste a mano, y solo cabe uno. Pulsa otra vez para cambiarlo: si luego quitas este, volverá el tuyo.");
            return;
        }
        // Unknown archives, and games that may have anti-cheat, need a second press.
        if ((card.Info is null || Warning.Length > 0) && _confirmed != card.Archive)
        {
            _confirmed = card.Archive;
            card.InstallText = "Sí, instalar";
            _say(card.Info is null ? $"No conozco este mod. ¿Seguro que es para {_game.Profile.Name}? Pulsa otra vez para instalarlo." : $"{Warning} Pulsa otra vez para instalarlo.");
            return;
        }
        Busy = true;
        _say($"Instalando {card.Name}…");
        var temp = Path.Combine(_hub.Handheld.DataFolder, "unpack", Guid.NewGuid().ToString("N"));
        try
        {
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
            (Busy, _confirmed) = (false, null);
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
