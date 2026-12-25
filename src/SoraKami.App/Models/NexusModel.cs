using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Mods;

namespace SoraKami.App.Models;

/// <summary>A mod that is on Nexus Mods.</summary>
public sealed partial class NexusCard(NexusMod mod, NexusModel owner)
{
    public NexusMod Mod => mod;
    public string Name => mod.Name;
    public string Initial => mod.Name[..1].ToUpperInvariant();
    public string What => mod.What;
    public string By => mod.Author.Length > 0 ? $"De {mod.Author}" : "Sin autor conocido";
    public string Likes => $"{mod.Likes:N0} apoyos{(mod.Adult ? " · Para adultos" : "")}";
    public string Details => string.Join(" · ", new[]
    {
        By, mod.Version.Length > 0 ? $"versión {mod.Version}" : null, mod.Updated is { } date ? $"actualizado el {date.ToLocalTime():d}" : null, Likes, $"{mod.Downloads:N0} descargas",
    }.OfType<string>());
    /// <summary>Not asked for until it is on the screen. Null if it has none: then the initial stays.</summary>
    public Task<Bitmap?> Picture => field ??= owner.PictureOf(mod);
    /// <summary>What its page says, once it has been read.</summary>
    internal NexusPage? Page { get; set; }

    [RelayCommand] private Task Enter() => owner.Enter(this);
}

/// <summary>Something that can be downloaded from the page of a mod.</summary>
public sealed partial class NexusFileCard(NexusFile file, Func<NexusFile, Action<double>, Task> fetch) : ObservableObject
{
    public string Name => file.Name;
    public string What => file.What;
    public string Button => Doing ?? (file.Saved is null ? "Descargar" : "Instalar");
    /// <summary>How far its download is, when it is done from here.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Button))] public partial string? Doing { get; private set; }
    public string Details => string.Join(" · ", new[]
    {
        file.Kind switch { NexusKind.Main => "Principal", NexusKind.Update => "Actualización", _ => "Opcional" }, file.Version.Length > 0 ? $"versión {file.Version}" : null,
        file.Bytes is { } bytes ? bytes < 1_000_000 ? $"{Math.Max(1, bytes / 1000):N0} kB" : bytes < 1_000_000_000 ? $"{bytes / 1e6:N0} MB" : $"{bytes / 1e9:N1} GB" : null,
        file.Date is { } date ? $"{date.ToLocalTime():d}" : null, file.Saved is null ? "SoraKami no sabe instalarlo" : null,
    }.OfType<string>());

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Fetch()
    {
        bool over = false; // what it was going to say may arrive after the end
        var progress = new Progress<double>(p => { if (!over) Doing = $"Descargando… {p:0 %}"; });
        try { await fetch(file, ((IProgress<double>)progress).Report); }
        finally { over = true; Doing = null; }
    }
}

/// <summary>The mods of a game on Nexus Mods: the list, and the page of one of them.</summary>
/// <param name="game">What Nexus calls it, or null.</param>
/// <param name="open">Opens the page of one.</param>
/// <param name="fetch">The player wants this file.</param>
/// <param name="adults">They have asked for those that are only for adults too. It may change at any moment.</param>
public sealed partial class NexusModel(NexusSearch nexus, string? game, Action<string> open, Func<NexusFile, Action<double>, Task> fetch, Func<bool> adults) : ObservableObject
{
    private CancellationTokenSource? _asking, _reading;
    private (string Text, bool Newest, bool Adults) _asked;
    private int? _next;

    public ObservableCollection<NexusCard> Found { get; } = [];
    /// <summary>There is something to look at for this game.</summary>
    [ObservableProperty] public partial bool Shown { get; private set; }
    internal void Allow(bool safe) { Shown = safe && game is not null; if (!Shown) Close(); }

    /// <summary>The player is looking through them.</summary>
    [ObservableProperty] public partial bool IsOpen { get; private set; }
    /// <summary>The one whose page is on the screen, or null for the list.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(InList))] public partial NexusCard? Mod { get; private set; }
    public bool InList => Mod is null;
    /// <summary>Another thing is on the screen. With the mod that they come back from, if it is that.</summary>
    public event Action<NexusCard?>? Went;

    [RelayCommand]
    private Task Open()
    {
        IsOpen = true;
        Went?.Invoke(null);
        return Found.Count == 0 || _asked.Adults != adults() ? Liked() : Task.CompletedTask;
    }

    /// <summary>With this written, for the player to look for it.</summary>
    internal void OpenFor(string wish)
    {
        _asking?.Cancel();
        Found.Clear();
        (Text, Status, MoreStatus, _next, HasMore, Mod, IsOpen) = (wish, "Pulsa «Buscar». Si no sale, prueba con parte del nombre en inglés.", "", null, false, null, true);
        Went?.Invoke(null);
    }

    /// <summary>The player comes back to what was on the screen, and may have changed their mind about what they want to see.</summary>
    internal void ComeBack() { if (_asked.Adults != adults()) { Close(); Found.Clear(); } }

    internal void Close()
    {
        _reading?.Cancel();
        if (!IsOpen) return;
        (Mod, IsOpen) = (null, false);
        Went?.Invoke(null);
    }

    /// <summary>From the page of a mod to the list, and from there out.</summary>
    internal void Back()
    {
        if (Mod is not { } from) { Close(); return; }
        _reading?.Cancel();
        Mod = null;
        Went?.Invoke(from);
    }

    internal Task<Bitmap?> PictureOf(NexusMod mod) => Task.Run(async () => await nexus.Picture(mod) is { } file ? Pictures.Decode(file, tall: true) : null);

    [ObservableProperty] public partial string PageText { get; private set; } = "";
    [ObservableProperty] public partial string PageStatus { get; private set; } = "";
    [ObservableProperty] public partial string Needs { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<NexusFileCard> Files { get; private set; } = [];
    /// <summary>For what is only there: its pictures, and what others say of it.</summary>
    [RelayCommand] private void OpenPage() { if (Mod is { } card) open(card.Mod.Page); }

    internal async Task Enter(NexusCard card)
    {
        _reading?.Cancel();
        var reading = _reading = new();
        (PageText, Needs, Files, PageStatus, Mod) = ("", "", [], card.Page is null ? "Abriendo…" : "", card);
        Went?.Invoke(null);
        try
        {
            var page = card.Page ??= await Task.Run(() => nexus.Read(card.Mod, reading.Token), reading.Token);
            if (reading.IsCancellationRequested) return;
            Needs = page.Needs.Count > 0 ? $"También necesita: {string.Join(", ", page.Needs)}." : "";
            Files = [.. page.Files.Select(f => new NexusFileCard(f, fetch))];
            PageText = page.Text;
            PageStatus = page.Files.Count == 0 ? "No tiene ningún archivo que descargar." : "";
            Went?.Invoke(null);
        }
        catch (OperationCanceledException) when (reading.IsCancellationRequested) { }
        catch (Exception e) when (Trouble.Expected(e)) { if (!reading.IsCancellationRequested) PageStatus = Trouble.Text(e); }
    }

    [ObservableProperty] public partial string Text { get; set; } = "";
    /// <summary>What it is doing, what it has found or what has gone wrong.</summary>
    [ObservableProperty] public partial string Status { get; private set; } = "";
    /// <summary>The same about "Ver más", which is so far down that the other cannot be seen.</summary>
    [ObservableProperty] public partial string MoreStatus { get; private set; } = "";
    /// <summary>More have been added, from this one on.</summary>
    public event Action<int>? Added;
    [ObservableProperty] public partial bool HasMore { get; private set; }

    // Concurrent, or the button would lose the focus while it works. The last one wins.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Search()
    {
        if (Text.Trim() is { Length: > 0 } text) return Ask(text, false, 0);
        _asking?.Cancel();
        MoreStatus = "";
        Status = "Escribe parte del nombre, en inglés.";
        return Task.CompletedTask;
    }
    [RelayCommand(AllowConcurrentExecutions = true)] private Task Liked() => Ask("", false, 0);
    [RelayCommand(AllowConcurrentExecutions = true)] private Task Newest() => Ask("", true, 0);
    [RelayCommand(AllowConcurrentExecutions = true)] private Task More() => _next is { } next ? Ask(_asked.Text, _asked.Newest, _asked.Adults == adults() ? next : 0) : Task.CompletedTask;

    private async Task Ask(string text, bool newest, int skip)
    {
        _asking?.Cancel();
        var asking = _asking = new();
        bool all = adults();
        if (skip == 0) Status = "Buscando en Nexus…"; else MoreStatus = "Buscando más…";
        try
        {
            var result = await Task.Run(() => nexus.Find(game!, text, newest, skip, all, asking.Token), asking.Token);
            if (asking.IsCancellationRequested) return;
            MoreStatus = "";
            if (skip == 0) Found.Clear();
            int before = Found.Count;
            foreach (var mod in result.Mods.Where(m => Found.All(f => f.Mod.Id != m.Id))) Found.Add(new(mod, this));
            (_asked, _next, HasMore) = ((text, newest, all), result.Next, result.Next is not null);
            var (what, count) = (text.Length > 0 ? $"con «{text}»" : newest ? "más recientes" : "más valorados", Found.Count);
            Status = count == 0 && HasMore ? "Aquí no hay ninguno que enseñar. Pulsa «Ver más»." : count == 0 ? text.Length > 0 ? $"No hay ninguno {what}. Prueba con otra palabra, en inglés." : "No hay ninguno para este juego."
                : !HasMore ? $"{count} {(count == 1 ? "mod" : "mods")} {what}." : text.Length > 0 ? $"{count} de los {result.Total:N0} mods {what}." : $"Los {count} {what}, de {result.Total:N0}.";
            if (skip > 0 && count > before) Added?.Invoke(before);
        }
        catch (OperationCanceledException) when (asking.IsCancellationRequested) { }
        catch (Exception e) when (Trouble.Expected(e))
        {
            if (asking.IsCancellationRequested) return;
            if (skip > 0) { MoreStatus = Trouble.Text(e); return; }
            Found.Clear();
            (_next, HasMore, MoreStatus, Status) = (null, false, "", Trouble.Text(e));
        }
    }
}
