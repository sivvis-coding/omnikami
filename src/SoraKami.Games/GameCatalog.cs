using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoraKami.Games;

/// <summary>Something wrong in a game folder, said so that it can be fixed without reading the code.</summary>
public sealed record GameError(string Game, string File, string Field, string Problem)
{
    public override string ToString() => $"{Game}/{File}{(Field.Length > 0 ? $" › {Field}" : "")}: {Problem}";
}

/// <summary>A game folder, wherever it is: on disk or inside the program.</summary>
/// <param name="Read">Returns the text of a file, or null if it is not there.</param>
public sealed record GameFolder(string Name, Func<string, string?> Read)
{
    public static IEnumerable<GameFolder> InDirectory(string root) =>
        !Directory.Exists(root) ? [] : Directory.GetDirectories(root).Order().Select(OnDisk);

    public static GameFolder OnDisk(string dir) => new(Path.GetFileName(dir), file =>
        Path.Combine(dir, file) is var path && File.Exists(path) ? File.ReadAllText(path) : null);
}

public sealed record GameCatalog(IReadOnlyList<GameProfile> Games, IReadOnlyList<GameError> Errors)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.Strict,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>
    /// Loads several groups of folders. A broken folder is reported and skipped, never fatal. A game in a
    /// later group replaces the same game in an earlier one, so a folder can be tried without rebuilding.
    /// </summary>
    public static GameCatalog Load(params IEnumerable<GameFolder>[] groups)
    {
        var games = new Dictionary<string, GameProfile>();
        var errors = new List<GameError>();
        foreach (var group in groups)
        {
            var seen = new Dictionary<int, string>();
            foreach (var folder in group)
            {
                GameProfile? profile;
                List<GameError> problems;
                try { (profile, problems) = Read(folder); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { (profile, problems) = (null, [new(folder.Name, "", "", $"cannot be read: {e.Message}")]); }
                errors.AddRange(problems);
                if (profile is null || problems.Count > 0) continue;
                if (profile.SteamAppId is { } app && !seen.TryAdd(app, profile.Id))
                {
                    errors.Add(new(folder.Name, "game.json", "steamAppId", $"'{seen[app]}' already covers this game. Add to that folder instead."));
                    continue;
                }
                games[profile.Id] = profile;
            }
        }
        return new([.. games.Values.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)], errors);
    }

    // What the files look like. Kept apart from GameProfile so that the code can change without breaking game folders.
    internal sealed record GameFile(
        string Id, string Name, string Exe, int? SteamAppId = null, string? NexusDomain = null, AntiCheat AntiCheat = AntiCheat.Unknown,
        SettingsFile? Settings = null, IReadOnlyList<OtherVersion>? OtherVersions = null, IReadOnlyList<Option>? AlwaysHas = null, IReadOnlyDictionary<Symptom, IReadOnlyList<RecipeStep>>? Recipes = null,
        [property: JsonPropertyName("$schema")] string? Schema = null);
    internal sealed record ModsFile(IReadOnlyList<ModInfo> Mods, [property: JsonPropertyName("$schema")] string? Schema = null);
    internal sealed record TrophiesFile(IReadOnlyDictionary<string, TrophyGuide> Trophies, [property: JsonPropertyName("$schema")] string? Schema = null);

    private static (GameProfile?, List<GameError>) Read(GameFolder folder)
    {
        var errors = new List<GameError>();
        T? Parse<T>(string file, bool required) where T : class
        {
            var text = folder.Read(file);
            if (text is null)
            {
                if (required) errors.Add(new(folder.Name, file, "", "this file is missing."));
                return null;
            }
            try
            {
                using (var raw = JsonDocument.Parse(text, new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }))
                    if (NullIn(raw.RootElement, "") is { } field)
                    {
                        errors.Add(new(folder.Name, file, field, "is null. If there is nothing to say, leave it out."));
                        return null;
                    }
                return JsonSerializer.Deserialize<T>(text, Json) ?? throw new JsonException("the file is empty.");
            }
            catch (JsonException e)
            {
                errors.Add(new(folder.Name, file, (e.Path ?? "").TrimStart('$', '.'), Plain(e)));
                return null;
            }
        }

        var game = Parse<GameFile>("game.json", required: true);
        var mods = Parse<ModsFile>("mods.json", required: false)?.Mods ?? [];
        var trophies = Parse<TrophiesFile>("trophies.json", required: false)?.Trophies ?? new Dictionary<string, TrophyGuide>();
        if (game is null) return (null, errors);

        new GameChecker(folder.Name, errors).Check(game, mods, trophies);
        return (new GameProfile
        {
            Id = game.Id, Name = game.Name, Exe = game.Exe, SteamAppId = game.SteamAppId, NexusDomain = game.NexusDomain, AntiCheat = game.AntiCheat,
            Settings = game.Settings, Recipes = game.Recipes ?? new Dictionary<Symptom, IReadOnlyList<RecipeStep>>(),
            OtherVersions = game.OtherVersions ?? [], AlwaysHas = game.AlwaysHas ?? [], Mods = mods, Trophies = trophies,
        }, errors);
    }

    // The serializer lets nulls into lists, where nobody expects them.
    private static string? NullIn(JsonElement e, string path) => e.ValueKind switch
    {
        JsonValueKind.Null => path,
        JsonValueKind.Array => e.EnumerateArray().Select((x, i) => NullIn(x, $"{path}[{i}]")).FirstOrDefault(p => p is not null),
        JsonValueKind.Object => e.EnumerateObject().Select(p => NullIn(p.Value, path.Length > 0 ? $"{path}.{p.Name}" : p.Name)).FirstOrDefault(p => p is not null),
        _ => null,
    };

    // The serializer's messages name C# types; say what to do instead.
    private static string Plain(JsonException e)
    {
        var m = e.Message;
        if (m.Contains("could not be mapped to any .NET member"))
            return $"'{m.Split('\'').ElementAtOrDefault(1)}' is not a known field. Check the spelling against schemas/.";
        if (m.Contains("missing required"))
            return $"missing: {m[(m.LastIndexOf(':') + 1)..].Trim().TrimEnd('.')}.";
        if (m.Contains("could not be converted"))
            return "this value is not one of the accepted ones. See schemas/ for the list.";
        return e.LineNumber is { } line ? $"not valid JSON near line {line + 1}: {m.Split(". Path")[0].Split(" LineNumber")[0]}" : m;
    }
}
