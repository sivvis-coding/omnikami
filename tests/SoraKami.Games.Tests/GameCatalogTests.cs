using System.Text.Json;
using SoraKami.Games;

namespace SoraKami.Games.Tests;

public class GameCatalogTests
{
    private const string Good = """
        { "id": "demo", "name": "Demo", "exe": "Demo.exe", "steamAppId": 10, "antiCheat": "none",
          "settings": { "path": "%LOCALAPPDATA%/Demo/config.xml", "format": "xml",
            "withEveryChange": { "preset": "CUSTOM" },
            "options": {
              "preset": { "key": "PRESET", "values": ["LOW", "CUSTOM"] },
              "renderScaleMin": { "key": "MIN", "min": 25, "max": 100, "step": 5 },
              "frameGeneration": { "key": "FG", "values": ["OFF", "FSR"], "off": "OFF" } } },
          "recipes": { "blurry": [ { "title": "Sube el mínimo", "why": "Porque sí.", "set": { "renderScaleMin": "60" } } ] } }
        """;
    private const string Mods = """
        { "mods": [ { "id": "smooth", "name": "Smooth", "what": "x", "url": "https://example.com", "files": ["dinput8.dll"], "needs": { "frameGeneration": "OFF" } } ] }
        """;

    private static GameFolder Folder(string game, string name = "demo", string? mods = null, string? trophies = null) => new(name, f => f switch
    {
        "game.json" => game, "mods.json" => mods, "trophies.json" => trophies, _ => null,
    });
    private static string OnlyError(GameFolder f) => Assert.Single(GameCatalog.Load([f]).Errors).ToString();

    [Fact]
    public void What_the_player_is_not_told_about_can_only_be_the_preset() =>
        Assert.Contains("settings.withEveryChange", OnlyError(Folder(Good.Replace("""{ "preset": "CUSTOM" }""", """{ "preset": "CUSTOM", "renderScaleMin": "25" }"""))));

    [Fact]
    public void Reads_a_complete_folder()
    {
        var c = GameCatalog.Load([Folder(Good, mods: Mods, trophies: """{ "trophies": { "A1": { "how": "Gana.", "missable": true } } }""")]);
        Assert.Empty(c.Errors);
        var g = Assert.Single(c.Games);
        Assert.Equal("MIN", g.Settings!.Options[Option.RenderScaleMin].Key);
        Assert.Equal("60", g.Recipes[Symptom.Blurry][0].Set![Option.RenderScaleMin]);
        Assert.True(g.Trophies["A1"].Missable);
        Assert.Equal("demo2", GameCatalog.Load([Folder(Good.Replace("\"steamAppId\": 10", "\"nexusDomain\": \"demo2\""))]).Games.Single().NexusDomain);
    }

    [Fact]
    public void A_broken_folder_does_not_hide_the_others()
    {
        var c = GameCatalog.Load([Folder("{ nope", "bad"), Folder(Good)]);
        Assert.Equal("demo", Assert.Single(c.Games).Id);
        Assert.Contains("not valid JSON near line 1", Assert.Single(c.Errors).Problem);
    }

    [Theory]
    [InlineData("\"antiCheat\"", "\"antiCheet\"", "'antiCheet' is not a known field")]
    [InlineData("\"none\"", "\"nope\"", "not one of the accepted ones")]
    [InlineData("\"exe\": \"Demo.exe\", ", "", "missing: 'exe'")]
    [InlineData("Demo.exe", "bin/Demo.exe", "without folders")]
    [InlineData("\"id\": \"demo\"", "\"id\": \"other\"", "name of the folder")]
    [InlineData("\"steamAppId\": 10", "\"nexusDomain\": \"demo/mods/7?x=\"", "'nexusmods.com/<this>/mods'")]
    [InlineData("\"steamAppId\": 10", "\"nexusDomain\": \"\"", "'nexusmods.com/<this>/mods'")]
    [InlineData("%LOCALAPPDATA%/Demo/", "C:/Users/me/", "must start with")]
    [InlineData("/Demo/config.xml", "/../config.xml", "cannot contain '..'")]
    [InlineData("config.xml", "SAVEDATA.BIN", "Saved games are off limits")]
    [InlineData("%LOCALAPPDATA%/Demo/", "%LOCALAPPDATA%///host/share/", "empty folder name")]
    [InlineData("%LOCALAPPDATA%/Demo/", "%LOCALAPPDATA%//ProgramData/", "empty folder name")]
    [InlineData("%LOCALAPPDATA%/Demo/", "%LOCALAPPDATA%/Demo./", "ends in a dot")]
    [InlineData("\"MIN\"", "\"a/@b c\"", "'Parent/@attribute'")]
    [InlineData("\"MIN\"", "\"a/@\"", "'Parent/@attribute'")]
    [InlineData("\"OFF\"", "\"1\\n[Other]\\nLoad=x\"", "can only have letters")]
    [InlineData("\"OFF\"", "\"1, \\\"b\\\": 2\"", "can only have letters")]
    [InlineData("\"OFF\"", "\"C:/evil.exe\"", "can only have letters")]
    [InlineData("\"60\"", "\"61\"", "'61' is not one of the accepted values")]
    [InlineData("{ \"renderScaleMin\": \"60\"", "{ \"shadows\": \"LOW\"", "not mapped")]
    [InlineData(", \"off\": \"OFF\"", "", "two at once")]
    public void Says_what_is_wrong_and_how_to_fix_it(string text, string replacement, string expected)
    {
        var c = GameCatalog.Load([Folder(Good.Replace(text, replacement))]);
        Assert.Empty(c.Games);
        Assert.Contains(c.Errors, e => e.ToString().Contains(expected));
    }

    [Theory]
    [InlineData("https://example.com", "http://example.com", "https link")]
    [InlineData("https://example.com", "javascript:alert(1)", "https link")]
    [InlineData("dinput8.dll", "../dinput8.dll", "inside the game folder")]
    [InlineData("dinput8.dll", "C:/Windows/a.dll", "inside the game folder")]
    [InlineData("dinput8.dll", "setup.exe", "is a program")]
    [InlineData("dinput8.dll", "setup.exe.", "ends in a dot")]
    [InlineData("dinput8.dll", "setup.exe ", "ends in a dot")]
    [InlineData("dinput8.dll", "a//x.dll", "empty folder name")]
    public void Refuses_dangerous_mods(string text, string replacement, string expected) =>
        Assert.Contains(GameCatalog.Load([Folder(Good, mods: Mods.Replace(text, replacement))]).Errors, e => e.ToString().Contains(expected));

    [Fact]
    public void Two_folders_for_the_same_game_are_reported() =>
        Assert.Contains("already covers this game", OnlyErrorOf(Folder(Good), Folder(Good.Replace("\"id\": \"demo\"", "\"id\": \"demo2\""), "demo2")));
    private static string OnlyErrorOf(params GameFolder[] f) => Assert.Single(GameCatalog.Load(f).Errors).ToString();

    [Fact]
    public void A_local_folder_replaces_the_built_in_one()
    {
        var c = GameCatalog.Load([Folder(Good)], [Folder(Good.Replace("\"name\": \"Demo\"", "\"name\": \"Mine\""))]);
        Assert.Empty(c.Errors);
        Assert.Equal("Mine", Assert.Single(c.Games).Name);
    }

    [Theory]
    [InlineData("Game Name: Edition.exe", null, "game-name-edition")]
    [InlineData("x.exe", 42, "steam-42")]
    public void Any_game_works_without_a_folder(string exe, int? app, string id)
    {
        var g = GameProfile.Generic("X", exe, app);
        Assert.Equal(id, g.Id);
        Assert.False(g.Tailored);
    }

    [Fact]
    public void Another_store_can_have_another_program_and_settings_file()
    {
        var game = new GameProfile
        {
            Id = "g", Name = "G", Exe = "G-Win64.exe", Settings = new("%APPDATA%/a.ini", SettingsFormat.Ini, new Dictionary<Option, OptionMap>()),
            OtherVersions = [new("G-WinGDK.exe", "%APPDATA%/b.ini"), new("G-Epic.exe")],
        };
        Assert.Equal(["G-Win64.exe", "G-WinGDK.exe", "G-Epic.exe"], game.Exes);
        Assert.Equal(["%APPDATA%/a.ini", "%APPDATA%/b.ini"], game.SettingsPaths(null));
        Assert.Equal(["%APPDATA%/b.ini", "%APPDATA%/a.ini"], game.SettingsPaths("g-wingdk.exe"));
        Assert.Equal(["%APPDATA%/a.ini", "%APPDATA%/b.ini"], game.SettingsPaths("G-Epic.exe"));
        Assert.Empty(GameProfile.Generic("x", "", 1).Exes);
    }

    [Theory]
    [InlineData("""{"exe":"dir/G.exe"}""", "otherVersions[0].exe")]
    [InlineData("""{"exe":"G2.exe","settingsPath":"C:/Windows/win.ini"}""", "otherVersions[0].settingsPath")]
    [InlineData("""{"exe":"G2.exe","settingsPath":"%APPDATA%/../x.ini"}""", "otherVersions[0].settingsPath")]
    [InlineData("""{"exe":"G2.exe","settingsPath":"%APPDATA%/x.exe"}""", "otherVersions[0].settingsPath")]
    public void Other_versions_are_held_to_the_same_rules(string version, string field)
    {
        var json = $$"""{"id":"g","name":"G","exe":"G.exe","otherVersions":[{{version}}],"settings":{"path":"%APPDATA%/a.ini","format":"ini","options":{"shadows":{"key":"A/B","values":["0"]} } } }""";
        var errors = GameCatalog.Load([new GameFolder("g", f => f == "game.json" ? json : null)]).Errors;
        Assert.Contains(errors, e => e.Field == field);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void A_piece_of_advice_changes_no_more_than_the_player_can_see_at_once(int changes, bool fine)
    {
        var all = new[] { "shadows", "effects", "textures", "terrain", "vegetation", "reflections" }.Take(changes).ToArray();
        string Each(string value) => string.Join(',', all.Select(o => $"\"{o}\":{value}"));
        var json = $$$"""
            {"id":"g","name":"G","exe":"G.exe","settings":{"path":"%APPDATA%/a.ini","format":"ini","options":{ {{{Each("""{"key":"A/B","values":["0"]}""")}}} } },
             "recipes":{"stutter":[{"title":"T","why":"W","set":{ {{{Each("\"0\"")}}} } }] } }
            """;
        var mods = $$$"""{"mods":[{"id":"m","name":"M","what":"W","url":"https://example.com","files":["m.dll"],"needs":{ {{{Each("\"0\"")}}} } }]}""";
        Assert.Equal(fine ? [] : ["recipes.stutter[0].set", "mods[0].needs"],
            GameCatalog.Load([new GameFolder("g", f => f switch { "game.json" => json, "mods.json" => mods, _ => null })]).Errors.Select(e => e.Field));
    }

    [Theory]
    [InlineData("game.json", """{"id":"g","name":"G","exe":"G.exe","otherVersions":[null]}""", "otherVersions[0]")]
    [InlineData("game.json", """{"id":"g","name":"G","exe":"G.exe","recipes":{"blurry":[null]}}""", "recipes.blurry[0]")]
    [InlineData("game.json", """{"id":"g","name":"G","exe":"G.exe","settings":{"path":"%APPDATA%/a.ini","format":"ini","options":{"shadows":null}}}""", "settings.options.shadows")]
    [InlineData("mods.json", """{"mods":[null]}""", "mods[0]")]
    [InlineData("mods.json", """{"mods":[{"id":"m","name":"M","what":"x","url":"https://example.com","files":[null]}]}""", "mods[0].files[0]")]
    [InlineData("trophies.json", """{"trophies":{"A":null}}""", "trophies.A")]
    [InlineData("mods.json", "null", "")]
    public void A_null_is_explained_and_never_fatal(string broken, string json, string field)
    {
        var catalog = GameCatalog.Load([new GameFolder("g", f => f == broken ? json : f == "game.json" ? """{"id":"g","name":"G","exe":"G.exe"}""" : null)]);
        Assert.Empty(catalog.Games);
        Assert.Contains(catalog.Errors, e => (e.File, e.Field) == (broken, field));
    }

    [Fact]
    public void A_folder_that_cannot_be_read_is_reported()
    {
        var catalog = GameCatalog.Load([new GameFolder("g", _ => throw new UnauthorizedAccessException("no")), new GameFolder("h", f => f == "game.json" ? """{"id":"h","name":"H","exe":"H.exe"}""" : null)]);
        Assert.Equal("h", catalog.Games.Single().Id);
        Assert.Single(catalog.Errors);
    }

    // --- the real folders and their schemas ---

    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(d!.FullName, "SoraKami.slnx"))) d = d.Parent;
        return d.FullName;
    }

    [Fact]
    public void Every_game_in_the_repository_is_valid()
    {
        var folders = GameFolder.InDirectory(Path.Combine(Root(), "games")).ToArray();
        var c = GameCatalog.Load(folders);
        Assert.Empty(c.Errors);
        Assert.Equal(folders.Length, c.Games.Count);
        Assert.All(folders, f => Assert.True(f.Read("README.md") is not null, $"{f.Name} has no README.md with its sources."));
    }

    [Fact]
    public void A_number_can_be_written_in_many_ways_unless_the_game_has_a_list()
    {
        OptionMap any = new("k", Min: 0, Max: 1), listed = new("k", ["0.50", "1.00"]);
        Assert.Equal((true, "0.5"), (any.Same("0.500000", "0.5"), any.Short("0.500000")));
        Assert.Equal((false, "0.50"), (listed.Same("0.5", "0.50"), listed.Short("0.50"))); // it has to be one of them
        Assert.Equal("Alto", any.Short("Alto"));
    }

    [Theory]
    [InlineData("game", typeof(SettingsFile), "/properties/settings")]
    [InlineData("game", typeof(OptionMap), "/$defs/option")]
    [InlineData("game", typeof(RecipeStep), "/$defs/step")]
    [InlineData("game", typeof(OtherVersion), "/properties/otherVersions/items")]
    [InlineData("game", typeof(When), "/$defs/step/properties/when")]
    [InlineData("mods", typeof(ModInfo), "/properties/mods/items")]
    [InlineData("trophies", typeof(TrophyGuide), "/properties/trophies/additionalProperties")]
    public void Schemas_list_the_same_fields_as_the_code(string schema, Type type, string at)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "schemas", $"{schema}.schema.json")));
        var node = at.Split('/', StringSplitOptions.RemoveEmptyEntries).Aggregate(json.RootElement, (n, p) => n.GetProperty(p));
        Assert.Equal(type.GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).Order(),
            node.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact]
    public void The_schema_explains_every_option()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "schemas", "game.schema.json")));
        var options = json.RootElement.GetProperty("properties").GetProperty("settings").GetProperty("properties").GetProperty("options").GetProperty("properties");
        Assert.Equal(Enum.GetNames<Option>().Select(JsonNamingPolicy.CamelCase.ConvertName).Order(), options.EnumerateObject().Select(p => p.Name).Order());
        Assert.All(options.EnumerateObject(), p => Assert.NotEmpty(p.Value.GetProperty("description").GetString()!));
    }

    [Theory, InlineData("game", 2), InlineData("mods", 1)]
    public void Every_list_of_options_in_the_schemas_has_them_all(string schema, int lists)
    {
        var all = Enum.GetNames<Option>().Select(JsonNamingPolicy.CamelCase.ConvertName).ToHashSet();
        var found = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(Root(), "schemas", $"{schema}.schema.json")), "\"enum\": (\\[[^]]*\\])")
            .Select(m => JsonSerializer.Deserialize<string[]>(m.Groups[1].Value)!).Where(l => l.Any(all.Contains)).ToArray();
        Assert.Equal(lists, found.Length);
        Assert.All(found, l => Assert.Equal(all.Order(), l.Order()));
    }
}
