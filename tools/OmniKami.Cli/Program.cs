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
    _ => Help(),
};

static int Help()
{
    Console.WriteLine("""
        omnikami new-game <steam-app-id> [folder]   Create games/<folder> with the name and trophies from Steam
        omnikami check-game [folder...]             Check game folders and say how to fix them (all if none given)
        omnikami driver                             Show what the AMD driver offers. Changes nothing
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
