using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Trophies;
using OmniKami.Windows;

namespace OmniKami.App.Models;

public sealed record TrophyRow(TrophyView View, bool Suggested)
{
    public string Id => View.Trophy.Id;
    public string Name => View.Covered ? "Trofeo oculto" : View.Trophy.Name;
    public string Mark => View.Mark.Done ? "済" : Suggested ? "★" : "";
    public string Side => View.Trophy.Target is { } t && !View.Mark.Done ? $"{View.Mark.Count} / {t}" : $"{View.Trophy.Percent:0} %";
}

public sealed partial class TrophiesModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly KnownGame _game;
    private readonly TrophyList _list;
    private readonly Action<string> _say;
    private bool _asked;

    [ObservableProperty] public partial IReadOnlyList<TrophyRow> Rows { get; private set; } = [];
    [ObservableProperty] public partial TrophyRow? Selected { get; set; }
    [ObservableProperty] public partial string Score { get; private set; } = "";
    [ObservableProperty] public partial double Percent { get; private set; }
    [ObservableProperty] public partial TrophyFilter Filter { get; private set; } = TrophyFilter.Missing;
    [ObservableProperty] public partial string Nothing { get; private set; } = "";

    public TrophiesModel(GameHub hub, KnownGame game, Action<string> say)
    {
        (_hub, _game, _say) = (hub, game, say);
        _list = hub.TrophiesOf(game);
        _list.LoadSaved();
        Show();
    }

    // --- the selected one ---

    public bool HasSelected => Selected is not null;
    public bool Covered => Selected?.View.Covered == true;
    public bool Uncovered => HasSelected && !Covered;
    public string Title => Selected?.Name ?? "";
    public string Description => Covered ? "Steam lo marca como oculto: puede contar algo de la historia." : Selected?.View.Trophy.Description ?? "";
    public string How => Selected?.View.Guide?.How ?? "Todavía no hay guía de este trofeo.";
    public string When => Selected?.View.Guide?.When is { } w ? $"Cuándo: {w}" : "";
    public string Missable => Selected?.View.Guide?.Missable switch { true => "Se puede perder: hazlo a tiempo.", false => "No se puede perder.", _ => "" };
    public string Rarity => Selected is { } s ? $"Lo tiene el {s.View.Trophy.Percent:0.#} % de los jugadores." : "";
    public bool Done => Selected?.View.Mark.Done == true;
    public string DoneText => Done ? "Marcar que me falta" : "Ya lo tengo";
    public bool HasCounter => Uncovered && Selected!.View.Trophy.Target is not null;
    public string Counter => Selected?.View.Trophy.Target is { } t ? $"{Selected.View.Mark.Count} de {t}" : "";
    public bool HasSource => Uncovered && Selected!.View.Guide?.Source is not null;
    public string Note
    {
        get => Selected?.View.Mark.Note ?? "";
        set
        {
            if (Selected is not { } s || value == Note) return;
            if (!Write(p => p.Set(s.Id, p[s.Id] with { Note = value.Length > 0 ? value : null }))) return;
            // Not Show(): it would take the focus away while writing.
            Rows = [.. Rows.Select(r => r.Id == s.Id ? r with { View = r.View with { Mark = _list.Progress[r.Id] } } : r)];
            SelectQuietly(s.Id);
            _hub.TellMarked(_game);
        }
    }

    private bool Write(Action<TrophyProgress> change)
    {
        try { change(_list.Progress); return true; }
        catch (Exception e) when (Trouble.Expected(e)) { _say($"No he podido guardar la marca. {Trouble.Text(e)}"); return false; }
    }

    private void Mark(Action<TrophyProgress> change)
    {
        if (!Write(change)) return;
        Show();
        _hub.TellMarked(_game);
    }

    /// <summary>The marks may have been changed in the other window.</summary>
    public void CatchUp()
    {
        if (Rows.Any(r => r.View.Mark != _list.Progress[r.Id]) || Score != ScoreText) Show();
    }

    private string ScoreText => _list.Score is var (done, total) ? $"{done} de {total}" : "";

    partial void OnSelectedChanged(TrophyRow? value) => OnPropertyChanged(string.Empty); // everything about the selected one

    /// <summary>To the next or the previous one in the list, going round.</summary>
    public void Move(int by)
    {
        if (Rows.Count == 0) return;
        int at = Rows.ToList().FindIndex(r => r.Id == Selected?.Id);
        Selected = Rows[(at + by + Rows.Count) % Rows.Count];
    }

    [RelayCommand] private void Pick(string filter) { Filter = Enum.Parse<TrophyFilter>(filter); Show(); }

    [RelayCommand]
    private void ToggleDone()
    {
        if (Selected is not { } s) return;
        Mark(p => p.SetDone(s.View.Trophy, !s.View.Mark.Done));
    }

    [RelayCommand]
    private void Count(string by)
    {
        if (Selected is not { } s) return;
        Mark(p => p.Count(s.View.Trophy, int.Parse(by)));
        if (_list.Progress[s.Id].Done) _say($"¡{s.Name} conseguido!");
    }

    [RelayCommand]
    private void Reveal()
    {
        if (Selected is not { } s) return;
        Mark(p => p.Set(s.Id, p[s.Id] with { Revealed = true }));
    }

    [RelayCommand] private void OpenSource() { if (Selected?.View.Guide?.Source is { } url) _hub.Handheld.OpenPage(url); }

    [RelayCommand]
    private void Search()
    {
        if (Selected is { } s) _hub.Handheld.OpenPage("https://duckduckgo.com/?q=" + Uri.EscapeDataString($"{_game.Profile.Name} trofeo \"{s.View.Trophy.Name}\" guía"));
    }

    /// <summary>Asks Steam for the list, once per visit. Without a connection the saved one stays.</summary>
    public async Task Load()
    {
        if (_asked) return;
        _asked = true;
        if (_list.Score.Total == 0) Nothing = "Pidiendo la lista a Steam…";
        bool fresh = await _list.Refresh(_hub.Handheld.Steam);
        if (!fresh) _asked = false;
        Show();
        if (!fresh && _list.Score.Total == 0)
            Nothing = _game.Profile.SteamAppId is null ? "Este juego no es de Steam, y de momento solo sé leer los trofeos de allí."
                : "Steam no responde o este juego no tiene trofeos. Vuelve a entrar para intentarlo otra vez.";
    }

    private void Show()
    {
        var keep = Selected?.Id;
        int at = Math.Max(0, Rows.ToList().FindIndex(r => r.Id == keep));
        var (done, total) = _list.Score;
        Score = ScoreText;
        Percent = total > 0 ? 100.0 * done / total : 0;
        var next = Filter is TrophyFilter.Missing ? _list.Next() : [];
        var ids = next.Select(n => n.Trophy.Id).ToHashSet();
        Rows = [.. next.Select(n => new TrophyRow(n, true)), .. _list.Show(Filter).Where(v => !ids.Contains(v.Trophy.Id)).Select(v => new TrophyRow(v, false))];
        // Stay on the same one or, if it has left the list, on the one that took its place.
        Selected = Rows.FirstOrDefault(r => r.Id == keep) ?? Rows.ElementAtOrDefault(Math.Min(at, Rows.Count - 1));
        Nothing = Rows.Count > 0 ? "" : total == 0 ? Nothing : Filter == TrophyFilter.Missing ? "¡Los tienes todos!" : "No hay ninguno aquí.";
        OnPropertyChanged(string.Empty);
    }

    private void SelectQuietly(string id) => Selected = Rows.First(r => r.Id == id);
}
