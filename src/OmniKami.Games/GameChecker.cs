namespace OmniKami.Games;

/// <summary>
/// Checks what the types cannot. Game folders are sent by anybody, so this is also the safety barrier:
/// settings files only where games keep them, https links only, and no programs.
/// </summary>
internal sealed class GameChecker(string folder, List<GameError> errors)
{
    private static readonly string[] Roots = ["%LOCALAPPDATA%/", "%APPDATA%/", "%DOCUMENTS%/", "%GAME%/"];
    private static readonly string[] SettingsExtensions = [".xml", ".ini", ".json", ".cfg"];

    public void Check(GameCatalog.GameFile game, IReadOnlyList<ModInfo> mods, IReadOnlyDictionary<string, TrophyGuide> trophies)
    {
        const string file = "game.json";
        Unless(game.Id == folder && GameProfile.Slug(game.Id) == game.Id, file, "id",
            $"must be the name of the folder ('{folder}'), in lowercase letters, digits and dashes.");
        Unless(game.Name.Trim().Length > 0, file, "name", "is empty.");
        CheckExe(game.Exe, "exe");
        Unless(game.SteamAppId is null or > 0, file, "steamAppId", "must be the number in the Steam store address.");
        Unless(game.NexusDomain is null || game.NexusDomain.Length is > 0 and < 100 && game.NexusDomain.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9'), file, "nexusDomain",
            "must be the name of the game in the address of its mods, 'nexusmods.com/<this>/mods', in lowercase letters and digits.");

        if (game.Settings is { } s) CheckSettings(s);
        var versions = game.OtherVersions ?? [];
        for (int i = 0; i < versions.Count; i++)
        {
            CheckExe(versions[i].Exe, $"otherVersions[{i}].exe");
            if (versions[i].SettingsPath is not { } path) continue;
            Unless(game.Settings is not null, file, $"otherVersions[{i}].settingsPath", "needs 'settings', which says what is in the file.");
            CheckPath(path, $"otherVersions[{i}].settingsPath");
        }
        foreach (var (symptom, steps) in game.Recipes ?? new Dictionary<Symptom, IReadOnlyList<RecipeStep>>())
            for (int i = 0; i < steps.Count; i++) CheckStep(steps[i], $"recipes.{Camel(symptom)}[{i}]", game.Settings, mods);

        for (int i = 0; i < mods.Count; i++) CheckMod(mods[i], i, mods, game.Settings);
        foreach (var (id, t) in trophies) Link(t.Source, "trophies.json", $"{id}.source");
    }

    private void CheckExe(string exe, string field) =>
        Unless(exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && exe.Length > 4 && exe.IndexOfAny(['/', '\\']) < 0, "game.json", field,
            "must be the file name of the running game, such as 'Game.exe', without folders. Task Manager › Details shows it; docs/add-a-game.md says how to find it without the game.");

    private void CheckPath(string written, string field)
    {
        const string file = "game.json";
        var path = written.Replace('\\', '/');
        Unless(Roots.Any(r => path.StartsWith(r, StringComparison.OrdinalIgnoreCase)), file, field,
            $"must start with {string.Join(", ", Roots)} so that it works for every player.");
        Unless(!path.Split('/').Contains(".."), file, field, "cannot contain '..'.");
        Unless(path.Split('/').All(Ordinary), file, field, "has an empty folder name, or one that ends in a dot or a space.");
        Unless(path.Count(c => c == '%') == 2 && path.IndexOfAny([':', '*', '?']) < 0, file, field,
            "can only use one %VARIABLE%, at the start, and no wildcards.");
        Unless(SettingsExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()), file, field,
            $"must be a settings file ({string.Join(", ", SettingsExtensions)}). Saved games are off limits.");
    }

    private void CheckSettings(SettingsFile s)
    {
        const string file = "game.json";
        CheckPath(s.Path, "settings.path");
        Unless(s.Options.Count > 0, file, "settings.options", "is empty: map at least one option.");

        foreach (var (option, map) in s.Options)
        {
            var field = $"settings.options.{Camel(option)}";
            Unless(map.Key.Trim('/', ' ').Length > 0, file, $"{field}.key", "is empty.");
            Unless(s.Format != SettingsFormat.Ini || map.Key.Contains('/'), file, $"{field}.key", "must be 'Section/Key' in an INI file.");
            Unless(s.Format != SettingsFormat.Xml || map.Key.Split('/').Select((p, n) => n > 0 && p.StartsWith('@') ? p[1..] : p).All(IsXmlName), file, $"{field}.key",
                "must be 'Name', 'Parent/Name' or 'Parent/@attribute' in an XML file.");
            foreach (var v in map.Values ?? []) Unless(OptionMap.IsPlain(v), file, $"{field}.values", $"'{v}' can only have letters, digits, spaces and . _ + -");
            bool range = map.Min is not null || map.Max is not null;
            Unless(map.Values is { Count: > 0 } != range, file, field, "needs either 'values' or 'min' and 'max', not both.");
            Unless(!range || map is { Min: { } min, Max: { } max } && min < max && map.Step is null or > 0, file, field, "needs 'min' below 'max' and a positive 'step'.");
            foreach (var (name, v) in new[] { ("on", map.On), ("off", map.Off) })
                Unless(v is null || map.Allows(v), file, $"{field}.{name}", $"'{v}' is not one of the accepted values.");
            Unless(option is not (Option.Upscaler or Option.FrameGeneration) || map.Off is not null, file, $"{field}.off",
                "is needed here: it is how OmniKami avoids running two at once.");
        }
        CheckValues(s.WithEveryChange, "game.json", "settings.withEveryChange", s);
        Unless(s.WithEveryChange?.Keys.All(o => o == Option.Preset) != false, file, "settings.withEveryChange", "can only have 'preset'.");
    }

    private void CheckStep(RecipeStep step, string field, SettingsFile? settings, IReadOnlyList<ModInfo> mods)
    {
        const string file = "game.json";
        Unless(step.Title.Trim().Length > 0 && step.Why.Trim().Length > 0, file, field, "needs a 'title' and a 'why'.");
        Unless(step.Set is null || step.Mod is null, file, field, "can have 'set' or 'mod', not both.");
        CheckValues(step.Set, file, $"{field}.set", settings);
        Unless(step.Mod is null || mods.Any(m => m.Id == step.Mod), file, $"{field}.mod", $"'{step.Mod}' is not in mods.json.");
        Link(step.Source, file, $"{field}.source");
    }

    private void CheckMod(ModInfo m, int i, IReadOnlyList<ModInfo> all, SettingsFile? settings)
    {
        const string file = "mods.json";
        var field = $"mods[{i}]";
        Unless(GameProfile.Slug(m.Id) == m.Id, file, $"{field}.id", "must use lowercase letters, digits and dashes.");
        Unless(all.Take(i).All(o => o.Id != m.Id), file, $"{field}.id", $"'{m.Id}' appears twice.");
        Unless(m.Url.Length > 0, file, $"{field}.url", "is empty.");
        Link(m.Url, file, $"{field}.url");
        Link(m.Source, file, $"{field}.source");
        Unless(m.Files.Count > 0, file, $"{field}.files", "is empty: list the files it adds, to detect clashes.");
        foreach (var f in m.Files.Append(m.Into ?? "").Concat(m.Rename?.SelectMany(r => new[] { r.Key, r.Value }) ?? []))
        {
            Unless(!Path.IsPathRooted(f) && !f.Contains(':') && !f.Split('/', '\\').Contains(".."), file, field, $"'{f}' must stay inside the game folder.");
            Unless(f.Length == 0 || f.TrimEnd('/', '\\').Split('/', '\\').All(Ordinary), file, field, $"'{f}' has an empty folder name, or one that ends in a dot or a space.");
            Unless(!SafePath.IsProgram(f), file, $"{field}.files", $"'{f}' is a program, and those are never installed.");
        }
        foreach (var to in m.Rename?.Values ?? [])
            Unless(m.Files.Contains(to), file, $"{field}.rename", $"'{to}' must also be in 'files'.");
        foreach (var c in m.ConflictsWith ?? [])
            Unless(all.Any(o => o.Id == c), file, $"{field}.conflictsWith", $"'{c}' is not in this file.");
        CheckValues(m.Needs, file, $"{field}.needs", settings);
    }

    private void CheckValues(IReadOnlyDictionary<Option, string>? values, string file, string field, SettingsFile? settings)
    {
        Unless(values is not { Count: > 5 }, file, field, "changes more than 5 options at once, and the player has to see them all before saying yes.");
        foreach (var (option, value) in values ?? new Dictionary<Option, string>())
        {
            if (settings?.Options.GetValueOrDefault(option) is not { } map)
                errors.Add(new(folder, file, $"{field}.{Camel(option)}", "is not mapped in game.json › settings.options."));
            else
                Unless(map.Allows(value), file, $"{field}.{Camel(option)}", $"'{value}' is not one of the accepted values.");
        }
    }

    private static bool Ordinary(string name) => SafePath.IsOrdinary(name) || name == ".."; // that one has its own message

    private static bool IsXmlName(string name)
    {
        try { return name.Length > 0 && System.Xml.XmlConvert.VerifyNCName(name) == name; }
        catch (System.Xml.XmlException) { return false; }
    }

    private void Link(string? url, string file, string field) =>
        Unless(url is null || Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps, file, field, "must be an https link.");

    private void Unless(bool ok, string file, string field, string problem)
    {
        if (!ok) errors.Add(new(folder, file, field, problem));
    }

    private static string Camel<T>(T value) where T : struct, Enum => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
