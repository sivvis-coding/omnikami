using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Mods;

namespace SoraKami.App.Models;

/// <summary>A mod that is on Nexus Mods.</summary>
public sealed partial class NexusCard(NexusMod mod, Action<string> open)
{
    public int Id => mod.Id;
    public string Name => mod.Name;
    public string What => mod.What;
    public string Details => string.Join(" · ", new[]
    {
        mod.Author.Length > 0 ? $"De {mod.Author}" : null, mod.Version.Length > 0 ? $"versión {mod.Version.TrimStart('v', 'V')}" : null,
        mod.Updated is { } date ? $"actualizado el {date.ToLocalTime():d}" : null, $"{mod.Likes:N0} apoyos", $"{mod.Downloads:N0} descargas",
    }.OfType<string>());

    [RelayCommand] private void Open() => open(mod.Page);
}

/// <summary>Looking for the mods of a game on Nexus Mods.</summary>
/// <param name="game">What Nexus calls it, or null.</param>
/// <param name="open">Opens the page of one.</param>
public sealed partial class NexusModel(NexusSearch nexus, string? game, Action<string> open) : ObservableObject
{
    private CancellationTokenSource? _asking;
    private (string Text, bool Newest) _asked;
    private int? _next;

    public ObservableCollection<NexusCard> Found { get; } = [];
    [ObservableProperty] public partial bool Shown { get; internal set; }
    /// <summary>It cannot be looked through here, but Nexus has a page for this game, and to open it no key is needed.</summary>
    [ObservableProperty] public partial bool HasPage { get; internal set; }
    [RelayCommand] private void OpenAll() => open($"https://www.nexusmods.com/{game}/mods/");
    [ObservableProperty] public partial string Text { get; set; } = "";
    /// <summary>What it is doing, what it has found or what has gone wrong.</summary>
    [ObservableProperty] public partial string Status { get; private set; } = "";
    /// <summary>The same about "Ver más", which is so far down that the other cannot be seen.</summary>
    [ObservableProperty] public partial string MoreStatus { get; private set; } = "";
    /// <summary>More have been added, from this one on.</summary>
    public event Action<int>? Added;
    [ObservableProperty] public partial bool HasMore { get; private set; }

    /// <summary>It is known where to look, and the player has a key.</summary>
    internal bool Ready => game is not null && nexus.Ready;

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
    [RelayCommand(AllowConcurrentExecutions = true)] private Task More() => _next is { } next ? Ask(_asked.Text, _asked.Newest, next) : Task.CompletedTask;

    private async Task Ask(string text, bool newest, int skip)
    {
        _asking?.Cancel();
        var asking = _asking = new();
        if (skip == 0) Status = "Buscando en Nexus…"; else MoreStatus = "Buscando más…";
        try
        {
            var result = await Task.Run(() => nexus.Find(game!, text, newest, skip, asking.Token), asking.Token);
            if (asking.IsCancellationRequested) return;
            MoreStatus = "";
            if (skip == 0) Found.Clear();
            int before = Found.Count;
            foreach (var mod in result.Mods.Where(m => Found.All(f => f.Id != m.Id))) Found.Add(new(mod, open));
            (_asked, _next, HasMore) = ((text, newest), result.Next, result.Next is not null);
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
