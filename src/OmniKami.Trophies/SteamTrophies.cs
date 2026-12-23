using System.Text.Json;
using System.Text.Json.Serialization;

namespace OmniKami.Trophies;

/// <param name="Percent">Players who have it, 0 to 100.</param>
/// <param name="Target">For trophies with a counter, how many are needed.</param>
public sealed record Trophy(string Id, string Name, string Description, bool Hidden, double Percent, int? Target);

/// <summary>Asks Steam for a game's public trophy list. No account and no key: Steam does not learn who asks.</summary>
public sealed class SteamTrophies(HttpClient http)
{
    private sealed record Reply(Body? Response);
    private sealed record Body(Entry[]? Achievements);
    private sealed record Entry(
        [property: JsonPropertyName("internal_name")] string? Id,
        [property: JsonPropertyName("localized_name")] string? Name,
        [property: JsonPropertyName("localized_desc")] string? Description,
        bool Hidden,
        [property: JsonPropertyName("player_percent_unlocked")] string? Percent,
        [property: JsonPropertyName("max_progress_int")] int? Target,
        bool Archived);

    /// <summary>An empty list means that the game has no trophies, or that Steam does not know it.</summary>
    /// <exception cref="HttpRequestException">No connection, or Steam is down.</exception>
    public async Task<IReadOnlyList<Trophy>> Fetch(int appId, string language, CancellationToken stop = default)
    {
        var url = $"https://api.steampowered.com/IPlayerService/GetGameAchievements/v1/?appid={appId}&language={Uri.EscapeDataString(language)}";
        return Parse(await http.GetStringAsync(url, stop));
    }

    public static IReadOnlyList<Trophy> Parse(string json) =>
        [.. (JsonSerializer.Deserialize<Reply>(json, JsonSerializerOptions.Web)?.Response?.Achievements ?? [])
            // Half an entry is worse than none: without a name there is nothing to show.
            .Where(e => !e.Archived && !string.IsNullOrEmpty(e.Id) && !string.IsNullOrEmpty(e.Name))
            .Select(e => new Trophy(e.Id!, e.Name!, e.Description ?? "", e.Hidden,
                double.TryParse(e.Percent, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : 0,
                e.Target is > 1 ? e.Target : null))];
}
