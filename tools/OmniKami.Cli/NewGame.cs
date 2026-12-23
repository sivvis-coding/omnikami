using System.Text.Json;
using System.Text.Json.Nodes;
using OmniKami.Games;
using OmniKami.Trophies;

namespace OmniKami.Cli;

/// <summary>Writes the starting point of a game folder with everything Steam already knows.</summary>
internal static class NewGame
{
    public static string GamesFolder()
    {
        for (var d = new DirectoryInfo(Environment.CurrentDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "OmniKami.slnx"))) return Path.Combine(d.FullName, "games");
        return Path.GetFullPath("games");
    }

    public static async Task<int> Create(int appId, string? folder)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        string name;
        IReadOnlyList<Trophy> trophies, spanish;
        try
        {
            var reply = JsonNode.Parse(await http.GetStringAsync($"https://store.steampowered.com/api/appdetails?appids={appId}&l=english&filters=basic"));
            if (reply?[$"{appId}"]?["data"]?["name"]?.GetValue<string>() is not { } found)
            {
                Console.WriteLine($"Steam has no game with number {appId}. It is in the address: store.steampowered.com/app/<number>");
                return 1;
            }
            name = found;
            trophies = await new SteamTrophies(http).Fetch(appId, "english");
            spanish = await new SteamTrophies(http).Fetch(appId, "spanish");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            Console.WriteLine($"Steam did not answer: {e.Message}");
            return 1;
        }

        var id = folder ?? GameProfile.Slug(name.Replace("™", "").Replace("®", "").Replace("'", ""));
        if (GameProfile.Slug(id) != id) { Console.WriteLine("The folder can only have lowercase letters, digits and dashes."); return 1; }
        var dir = Path.Combine(GamesFolder(), id);
        if (Directory.Exists(dir)) { Console.WriteLine($"games/{id} already exists. Edit it instead."); return 1; }
        Directory.CreateDirectory(dir);

        Write("game.json", new() { ["$schema"] = "../../schemas/game.schema.json", ["id"] = id, ["name"] = name, ["exe"] = "", ["steamAppId"] = appId });
        if (trophies.Count > 0)
            Write("trophies.json", new()
            {
                ["$schema"] = "../../schemas/trophies.schema.json",
                ["trophies"] = new JsonObject(trophies.Select(t => KeyValuePair.Create(t.Id, (JsonNode?)new JsonObject { ["name"] = t.Name }))),
            });
        File.WriteAllText(Path.Combine(dir, "README.md"), $"""
            # {name}

            ## Sources


            ## Still to be confirmed

            - Everything. Nobody has tried this on the handheld yet.

            """.ReplaceLineEndings("\n"));
        // What each one asks for, at hand while writing the guides. Steam's words stay out of the repository.
        var notes = Path.Combine(dir, "steam-trophies.txt");
        if (trophies.Count > 0)
            File.WriteAllLines(notes, trophies.Select(t => spanish.FirstOrDefault(s => s.Id == t.Id) is { } es
                ? $"{t.Id}: {t.Name} | {t.Description} | {es.Name} | {es.Description}" : $"{t.Id}: {t.Name} | {t.Description}"));

        Console.WriteLine($"""
            Created games/{id} with {trophies.Count} trophies.
            steam-trophies.txt says what each one asks for, in English and Spanish. It is only for you: git ignores it.
            Next: put the program's file name in game.json › exe, then follow docs/add-a-game.md.
            Check it with: omnikami check-game {id}
            """);
        return 0;

        void Write(string file, JsonObject content) =>
            File.WriteAllText(Path.Combine(dir, file), content.ToJsonString(GameCatalog.Json).ReplaceLineEndings("\n") + "\n");
    }
}
