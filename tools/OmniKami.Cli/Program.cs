using System.Text.Json;
using OmniKami.Cli;
using OmniKami.Games;
using OmniKami.Trophies;
using OmniKami.Windows;

Console.OutputEncoding = System.Text.Encoding.UTF8;
return args switch
{
    ["new-game", var app] when int.TryParse(app, out var id) => await NewGame.Create(id, null),
    ["new-game", var app, var folder] when int.TryParse(app, out var id) => await NewGame.Create(id, folder),
    ["check-game", .. var names] => CheckGames(names),
    ["driver"] => ShowDriver(),
    ["status"] => ShowStatus(),
    _ => Help(),
};

static int Help()
{
    Console.WriteLine("""
        omnikami new-game <steam-app-id> [folder]   Create games/<folder> with the name and trophies from Steam
        omnikami check-game [folder...]             Check game folders and say how to fix them (all if none given)
        omnikami driver                             Show what the AMD driver offers. Changes nothing
        omnikami status                             Show what is detected on this machine. Changes nothing
        """);
    return 2;
}

static int CheckGames(string[] names)
{
    var folders = GameFolder.InDirectory(NewGame.GamesFolder()).ToArray();
    foreach (var missing in names.Except(folders.Select(f => f.Name)))
    {
        Console.WriteLine($"There is no folder games/{missing}.");
        return 1;
    }
    // Load everything, so that two folders for the same game are noticed.
    var catalog = GameCatalog.Load(folders);
    bool Wanted(string name) => names.Length == 0 || names.Contains(name);
    var errors = catalog.Errors.Where(e => Wanted(e.Game)).ToArray();
    foreach (var e in errors) Console.WriteLine($"✗ {e}");
    foreach (var g in catalog.Games.Where(g => Wanted(g.Id)))
    {
        int guided = g.Trophies.Values.Count(t => t.How is not null);
        Console.WriteLine($"✓ {g.Name}: {g.Settings?.Options.Count ?? 0} options, {g.Recipes.Sum(r => r.Value.Count)} recipe steps, "
            + $"{g.Mods.Count} mods, {guided} of {g.Trophies.Count} trophies explained");
    }
    if (errors.Length > 0) Console.WriteLine($"\n{errors.Length} thing(s) to fix. Fields are explained in schemas/ and docs/add-a-game.md.");
    return errors.Length == 0 ? 0 : 1;
}

static int ShowDriver()
{
    using var amd = Adlx.TryOpen(out var problem);
    if (amd is null) { Console.WriteLine(problem); return 1; }
    var s = amd.Read();
    Console.WriteLine($"GPU:       {amd.GpuName}");
    Console.WriteLine($"FPS limit: {s.Cap}  range {(s.Cap is null ? "-" : amd.CapRange())}");
    Console.WriteLine($"RSR:       {s.Rsr}\nRIS:       {s.Ris}\nAFMF:      {s.Afmf}");
    foreach (var p in amd.Problems) Console.WriteLine($"Problem:   {p}");
    return 0;
}

static int ShowStatus()
{
    var steam = SteamLibrary.Installed();
    var catalog = GameCatalog.Load(GameFolder.InDirectory(NewGame.GamesFolder()));
    var known = catalog.Games.Select(g => new KnownGame(g, steam.FirstOrDefault(s => s.AppId == g.SteamAppId)?.Folder))
        .Concat(steam.Where(s => catalog.Games.All(g => g.SteamAppId != s.AppId)).Select(s => new KnownGame(GameProfile.Generic(s.Name, "", s.AppId), s.Folder, s.Build))).ToArray();
    using var amd = Adlx.TryOpen(out _);
    var m = Machine.Now(amd?.Read() ?? new(), amd?.GpuName ?? "", [], null);
    Console.WriteLine($"""
        Steam:      {SteamLibrary.SteamFolder() ?? "not installed"}, {steam.Count} games
        Running:    {GameWatcher.Find(known)?.Game.Profile.Name ?? "no game"}, among {GameWatcher.Programs().Count} programs
        Measuring:  {new MeasurePermission(Path.Combine(Path.GetTempPath(), "omnikami-permission")).State()}
        Power:      {(m.OnBattery ? "battery" : "plugged in")}, {m.PowerMode}
        Screen:     {Machine.RefreshHz()} Hz
        Since boot: {m.HoursSinceBoot} h, {(m.SleptSinceBoot ? "has slept" : "has not slept")}
        Memory:     {m.FreeMemoryMb} MB free
        GPU driver: {m.GpuDriver}
        Helpers:    {(m.Helpers.Count > 0 ? string.Join(", ", m.Helpers) : "none")}
        """);
    return 0;
}
