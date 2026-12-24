using System.Text.Json;
using SoraKami.Games;

namespace SoraKami.Trophies;

public enum TrophyFilter { Missing, All, Done, Counters, Hidden }

/// <summary>One trophy with everything there is to show: Steam's text, our guide and the player's marks.</summary>
public sealed record TrophyView(Trophy Trophy, TrophyGuide? Guide, TrophyMark Mark)
{
    /// <summary>Hidden trophies stay covered until the player has them or asks to see them.</summary>
    public bool Covered => Trophy.Hidden && !Mark.Done && !Mark.Revealed;
}

/// <summary>A game's trophies. The last list from Steam is kept, so everything works without a connection.</summary>
/// <param name="progress">The player's marks, if somebody else is already using them: two copies would overwrite each other.</param>
public sealed class TrophyList(GameProfile game, string folder, TrophyProgress? progress = null)
{
    private readonly string _saved = Path.Combine(folder, $"{game.Id}.steam.json");
    private IReadOnlyList<Trophy> _trophies = [];

    public TrophyProgress Progress { get; } = progress ?? new(ProgressPath(folder, game.Id));
    public static string ProgressPath(string folder, string gameId) => Path.Combine(folder, $"{gameId}.progress.json");

    public void LoadSaved() => _trophies = SafeFile.Read<Trophy[]>(_saved) ?? _trophies;

    /// <summary>Returns false if Steam could not be reached or sent nothing useful. The saved list stays.</summary>
    public async Task<bool> Refresh(SteamTrophies steam, CancellationToken stop = default)
    {
        if (game.SteamAppId is not { } app) return false;
        try
        {
            var fresh = await steam.Fetch(app, "spanish", stop);
            if (fresh.Count == 0) return false;
            _trophies = fresh;
            try { SafeFile.Write(_saved, fresh); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it is only for the next time without a connection
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !stop.IsCancellationRequested) { return false; }
    }

    /// <summary>Marks the ones that the player has on Steam. It never takes a mark away: Steam may not have been open here for a while.</summary>
    /// <returns>How many were not marked.</returns>
    public int Has(IReadOnlySet<string> unlocked)
    {
        var fresh = _trophies.Where(t => unlocked.Contains(t.Id) && !Progress[t.Id].Done).ToArray();
        Progress.SetDone(fresh);
        return fresh.Length;
    }

    public (int Done, int Total) Score => (_trophies.Count(t => Progress[t.Id].Done), _trophies.Count);

    public IReadOnlyList<TrophyView> Show(TrophyFilter filter) => [.. All().Where(v => filter switch
    {
        TrophyFilter.Missing => !v.Mark.Done,
        TrophyFilter.Done => v.Mark.Done,
        TrophyFilter.Counters => v.Trophy.Target is not null,
        TrophyFilter.Hidden => v.Trophy.Hidden,
        _ => true,
    })];

    /// <summary>
    /// What to go for now. First the ones that can be missed for good, then the ones already under way,
    /// then those most players manage. Covered ones are left out: suggesting them would be a spoiler.
    /// </summary>
    public IReadOnlyList<TrophyView> Next(int count = 3) => [.. All()
        .Where(v => !v.Mark.Done && !v.Covered)
        .OrderByDescending(v => v.Guide?.Missable == true)
        .ThenByDescending(v => v.Trophy.Target is { } t && v.Mark.Count * 2 >= t)
        .ThenByDescending(v => v.Trophy.Percent)
        .Take(count)];

    private IEnumerable<TrophyView> All() => _trophies.Select(t => new TrophyView(t, game.Trophies.GetValueOrDefault(t.Id), Progress[t.Id]));
}
