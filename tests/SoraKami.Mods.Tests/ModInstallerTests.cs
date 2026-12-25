using System.Runtime.InteropServices;
using SoraKami.Games;
using SoraKami.Mods;

namespace SoraKami.Mods.Tests;

public class ModInstallerTests : InFolder
{
    private string Game => Path.Combine(_root, "game");
    private readonly ModInstaller _mods;

    public ModInstallerTests()
    {
        Write("game/Nioh3.exe", "game");
        Write("game/data/a.bin", "original");
        _mods = new(Game, Path.Combine(_root, "store"));
    }

    private string Write(string path, string text)
    {
        var full = Path.GetFullPath(path, _root); // as Windows would list it
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }
    private string Unpacked(string name) => Path.Combine(_root, name);
    /// <summary>Installs a recommended mod.</summary>
    private InstalledMod Put(string name, params string[] files)
    {
        foreach (var f in files) Write($"m/{f}", "x");
        return _mods.Install(name, Unpacked("m"), modId: name.ToLowerInvariant());
    }
    private Dictionary<string, string> Snapshot() => Directory.EnumerateFiles(Game, "*", SearchOption.AllDirectories)
        .ToDictionary(f => Path.GetRelativePath(Game, f), File.ReadAllText);
    /// <summary>What there was not before, written the same in Windows and in Linux.</summary>
    private IEnumerable<string> New(Dictionary<string, string> before) => Snapshot().Keys.Except(before.Keys).Select(f => f.Replace('\\', '/')).Order();

    [Fact]
    public void Installing_and_removing_leaves_the_game_exactly_as_it_was()
    {
        var before = Snapshot();
        Write("m/My mod/data/a.bin", "modded");      // wrapped in a folder, replaces a file
        Write("m/My mod/mods/new/b.txt", "new");     // brings a new folder
        var mod = _mods.Install("Texturas", Unpacked("m"));

        Assert.Equal("modded", Snapshot()[Path.Combine("data", "a.bin")]);
        Assert.Single(_mods.Installed());
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
        Assert.False(Directory.Exists(Path.Combine(Game, "mods")));
        Assert.Empty(_mods.Installed());
    }

    [Fact]
    public void Keeps_the_game_folder_name_when_the_game_has_it()
    {
        Write("m/data/a.bin", "modded");
        _mods.Install("Texturas", Unpacked("m"));
        Assert.Equal("modded", Snapshot()[Path.Combine("data", "a.bin")]);
    }

    [Theory] // the program is in tool/bin/x64
    [InlineData("fix.asi", "tool/bin/x64/fix.asi")]
    [InlineData("My mod/v2/fix.asi", "tool/bin/x64/fix.asi")]
    [InlineData("archive/pc/mod/x.archive", "tool/archive/pc/mod/x.archive")]
    [InlineData("My mod/archive/pc/mod/x.archive", "tool/archive/pc/mod/x.archive")]
    [InlineData("bin/x64/fix.asi,scripts/x.reds,readme/a.dat", "tool/bin/x64/fix.asi,tool/scripts/x.reds,tool/readme/a.dat")] // all together, as whoever made it laid it out
    [InlineData("tool/bin/x64/fix.asi", "tool/bin/x64/fix.asi")]
    [InlineData("x64/fix.asi", "tool/bin/x64/fix.asi")]
    [InlineData("both/x.bin", "tool/bin/x64/both/x.bin")] // there are two, and the one next to the program is the closest
    // The ones that the loaders of mods look in are not there until somebody brings them.
    [InlineData("natives/stm/x.tex", "tool/bin/x64/natives/stm/x.tex")]
    [InlineData("My mod/Mods/Skin/x.ini", "tool/bin/x64/Mods/Skin/x.ini")]
    [InlineData("Unknown/Folder/x.bin", "tool/bin/x64/x.bin")]
    // What the program only looks for next to it stays there with what comes beside it, whatever happens to the rest.
    [InlineData("version.dll,fix.ini,archive/x.archive", "tool/bin/x64/version.dll,tool/bin/x64/fix.ini,tool/archive/x.archive")]
    [InlineData("My mod/version.dll,My mod/fix.ini,My mod/archive/x.archive", "tool/bin/x64/version.dll,tool/bin/x64/fix.ini,tool/archive/x.archive")]
    [InlineData("bin/x64/version.dll,bin/x64/new/x.asi,r6/x.reds", "tool/bin/x64/version.dll,tool/bin/x64/new/x.asi,tool/r6/x.reds")]
    [InlineData("bin/x64/version.dll,bin/x64_new/a.bin", "tool/bin/x64/version.dll,tool/bin/x64_new/a.bin")]
    [InlineData("fix.ini,Steam/version.dll,Steam/new/x.asi", "tool/bin/x64/fix.ini,tool/bin/x64/version.dll,tool/bin/x64/new/x.asi")]
    public void A_mod_goes_where_the_game_has_the_folders_that_it_brings(string files, string goes)
    {
        foreach (var f in new[] { "tool/bin/x64/Game.exe", "tool/bin/x64/both/a.bin", "tool/archive/pc/a.archive", "tool/both/a.bin" }) Write($"game/{f}", "game");
        ModInstaller From(string top) => new(Path.Combine(_root, top, "tool/bin/x64"), Path.Combine(_root, "store"), root: Path.Combine(_root, top));
        var before = Snapshot();
        foreach (var f in files.Split(',')) Write($"m/{f}", "mod");
        var mod = From("game").Install("X", Unpacked("m"));
        Assert.Equal(goes.Split(',').Order(), New(before));
        Assert.Contains("Choca con «X»", Assert.Throws<ModException>(() => From("game").Install("Y", Unpacked("m"))).Message);

        Directory.Move(Game, Path.Combine(_root, "moved"));
        Assert.Empty(From("moved").Uninstall(mod.Id));
        Directory.Move(Path.Combine(_root, "moved"), Game);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Two_files_for_the_same_place_are_too_many()
    {
        Write("game/tool/bin/x64/Game.exe", "game");
        foreach (var f in new[] { "version.dll", "Fix.ini", "bin/x64/fix.ini" }) Write($"m/{f}", "mod");
        ModInstaller mods = new(Path.Combine(Game, "tool/bin/x64"), Path.Combine(_root, "store"), root: Game);
        Assert.StartsWith("Trae dos veces ", Assert.Throws<ModException>(() => mods.Install("X", Unpacked("m"))).Message);
        Assert.Empty(PutArchive("X", "a.bin", "a.bin").Skipped!); // but the archive may have the same one twice
    }

    [Fact]
    public void A_recommended_one_is_known_there_too()
    {
        Write("game/tool/bin/x64/Game.exe", "game");
        Write("game/tool/archive/a.bin", "game");
        ModInstaller mods = new(Path.Combine(Game, "tool/bin/x64"), Path.Combine(_root, "store"), root: Game);
        ModInfo known = new("sharp", "Sharp", "x", "https://example.com", ["archive/mod/sharp.bin"]);
        Assert.Empty(mods.Present([known]));
        Write("game/tool/archive/mod/sharp.bin", "mod");
        Assert.Equal(["sharp"], mods.Present([known]));
        Write("game/tool/bin/x64/sharp.asi", "mod");
        Assert.Equal(["sharp"], mods.Present([known with { Files = ["bin/x64/sharp.asi", .. known.Files] }])); // all from the same folder, as the guide says to write them
        Assert.Equal([Path.Combine(Game, "tool", "archive", "mod", "sharp.bin")], mods.Found([known]).Single().Files);
        mods.TakeOut(mods.Found([known]).Single());
        Assert.False(Directory.Exists(Path.Combine(Game, "tool", "archive", "mod")));
        Write("game/tool/bin/x64/sharp.bin", "of something else");
        Assert.Empty(mods.Present([known, known with { Files = ["new/sharp.bin"] }]));
    }

    [Fact]
    public void What_gets_in_under_another_name_goes_next_to_the_program_too()
    {
        foreach (var f in new[] { "tool/bin/x64/Game.exe", "licenses/a.bin" }) Write($"game/{f}", "game");
        foreach (var f in new[] { "Scaler.dll", "Scaler.ini", "licenses/b.bin" }) Write($"m/{f}", "mod");
        var before = Snapshot();
        new ModInstaller(Path.Combine(Game, "tool/bin/x64"), Path.Combine(_root, "store"), root: Game)
            .Install("X", Unpacked("m"), rename: new Dictionary<string, string> { ["Scaler.dll"] = "dxgi.dll" }, modId: "x");
        Assert.Equal(["licenses/b.bin", "tool/bin/x64/Scaler.ini", "tool/bin/x64/dxgi.dll"], Snapshot().Keys.Except(before.Keys).Select(f => f.Replace('\\', '/')).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Does_not_overwrite_a_file_the_game_updated_later()
    {
        Write("m/data/a.bin", "modded");
        var mod = _mods.Install("Texturas", Unpacked("m"));
        Write("game/data/a.bin", "updated by Steam");
        Assert.Single(_mods.Uninstall(mod.Id));
        Assert.Equal("updated by Steam", Snapshot()[Path.Combine("data", "a.bin")]);
        Assert.Empty(_mods.Installed());
    }

    [Theory]
    [InlineData("data/a.bin")] // the first one that it was going to replace
    [InlineData("data/z.bin")] // when it had already replaced another
    public void An_install_that_Windows_does_not_allow_leaves_nothing_half_done(string file)
    {
        Write("game/data/z.bin", "original too");
        var before = Snapshot();
        // Nobody can write that one, neither to put the mod nor to put it back.
        Directory.CreateDirectory(Path.Combine(Game, $"{file}.omnikami"));
        Assert.StartsWith("No he podido copiar el mod y lo he dejado todo como estaba.", Assert.Throws<ModException>(() => Put("X", "data/a.bin", "data/z.bin", "new.dll")).Message);
        Assert.Equal(before, Snapshot());
        Assert.Empty(_mods.Installed());
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_root, "store")));
    }

    [Theory, InlineData(true), InlineData(false)] // until v0.1.5 a file could be cut in half too
    public void An_install_cut_half_way_can_be_undone(bool whole)
    {
        var before = Snapshot();
        Write("m/data/a.bin", "modded");
        Write("m/sub/fix.dll", "library");
        Write("m/then/b.bin", "never got there");
        var mod = _mods.Install("X", Unpacked("m"));
        Directory.Delete(Path.Combine(Game, "then"), recursive: true);
        // As if the battery had died while copying.
        var record = Path.Combine(_root, "store", mod.Id, "mod.json");
        File.WriteAllText(record, File.ReadAllText(record).Replace("\"Complete\":true", "\"Complete\":false").Replace("\"Whole\":true", $"\"Whole\":{(whole ? "true" : "false")}"));
        if (!whole) Write("game/data/a.bin", "mod");
        File.Delete(Path.Combine(Game, "sub", "fix.dll"));
        Write("game/sub/fix.dll.omnikami", "lib");

        Assert.False(_mods.Installed().Single().Complete);
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
        Assert.Equal(["data"], Directory.GetDirectories(Game).Select(d => Path.GetFileName(d)));
    }

    [Fact]
    public void What_somebody_put_after_it_was_cut_half_way_stays()
    {
        Write("m/data/a.bin", "modded");
        Write("m/dxgi.dll", "mod");
        var mod = _mods.Install("X", Unpacked("m"));
        SafeFile.Write(Path.Combine(_root, "store", mod.Id, "mod.json"), mod with { Complete = false }); // the battery died,
        Write("game/data/a.bin", "updated by Steam"); // and nobody looked at the mods again for a while
        Write("game/dxgi.dll", "mine");
        Assert.Equal(["a.bin", "dxgi.dll"], _mods.Uninstall(mod.Id).Select(f => Path.GetFileName(f)).Order());
        Assert.Equal(("updated by Steam", "mine"), (Snapshot()[Path.Combine("data", "a.bin")], Snapshot()["dxgi.dll"]));
    }

    [Fact]
    public void Half_a_file_does_not_stay_when_somebody_has_changed_the_whole_one()
    {
        Write("m/data/a.bin", "modded");
        var mod = _mods.Install("X", Unpacked("m"));
        Write("game/data/a.bin.omnikami", "orig"); // the battery died while it was coming out
        Write("game/data/a.bin", "updated by Steam");
        Assert.Single(_mods.Uninstall(mod.Id));
        Assert.Equal(["a.bin"], Directory.GetFiles(Path.Combine(Game, "data")).Select(f => Path.GetFileName(f)));
    }

    [Fact]
    public void One_that_is_left_half_out_says_so_and_can_be_finished()
    {
        Write("game/a.bin", "original too");
        var before = Snapshot();
        var mod = Put("X", "a.bin", "data/a.bin", "new.dll");
        var inUse = Directory.CreateDirectory(Path.Combine(Game, "a.bin.omnikami")); // nobody can write that one
        Assert.StartsWith("Se ha quedado a medias.", Assert.Throws<ModException>(() => _mods.Uninstall(mod.Id)).Message);
        Assert.False(_mods.Installed().Single().Complete);
        // It went in before the others, so it is the last one out. Any other way there might be no room for all of them.
        Assert.Equal(before.Keys.Order(), Snapshot().Keys.Order());
        Assert.Equal(("x", "original"), (Snapshot()["a.bin"], Snapshot()[Path.Combine("data", "a.bin")]));
        inUse.Delete();
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task With_its_card_pulled_out_half_way_it_is_not_forgotten()
    {
        var (before, card) = (Snapshot(), Path.Combine(_root, "card"));
        Write("m/a.dll", "mod");
        Write("m/new/b.dll", "mod");
        Directory.CreateDirectory(Path.Combine(Game, "new", "b.dll")); // that one cannot go in, and it takes a second to give up
        // Each on a thread of its own: waiting for a free one could take longer than that second. And if it has given up already there is nothing to wait for.
        var installing = Task.Factory.StartNew(() => _mods.Install("X", Unpacked("m")), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        while (!File.Exists(Path.Combine(Game, "new", "b.dll.omnikami")) && !installing.IsCompleted) Thread.Sleep(1);
        for (bool there = true; there && !installing.IsCompleted; there = Directory.Exists(Game))
            try { Directory.Move(Game, card); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Windows does not let it go while that file is open
        Assert.StartsWith("Se ha quedado a medias.", (await Assert.ThrowsAsync<ModException>(() => installing)).Message);
        Directory.Move(card, Game);
        Assert.True(File.Exists(Path.Combine(Game, "a.dll")));
        Assert.Empty(_mods.Uninstall(_mods.Installed().Single().Id));
        Directory.Delete(Path.Combine(Game, "new"), recursive: true);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Nothing_of_it_is_left_behind_though_the_game_has_it_read_only()
    {
        File.SetAttributes(Path.Combine(Game, "data", "a.bin"), FileAttributes.ReadOnly);
        Write("m/data/a.bin", "modded");
        Assert.Empty(_mods.Uninstall(_mods.Install("X", Unpacked("m")).Id)); // Windows does not delete what is read-only
        Assert.Equal(("original", true), (Snapshot()[Path.Combine("data", "a.bin")], File.GetAttributes(Path.Combine(Game, "data", "a.bin")).HasFlag(FileAttributes.ReadOnly)));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_root, "store")));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void With_its_game_somewhere_else_and_changed_the_original_is_not_forgotten(bool steam)
    {
        ModInstaller In(string top) => new(Path.Combine(_root, top), Path.Combine(_root, "store"), root: steam ? Path.Combine(_root, top) : null);
        Write("m/data/a.bin", "mod");
        var mod = In("game").Install("X", Unpacked("m"));
        Write("game/data/a.bin", "changed by an update");
        Directory.Move(Game, Path.Combine(_root, "moved"));
        Assert.Equal([Path.Combine("data", "a.bin")], In("moved").Uninstall(mod.Id));
        Assert.Equal("changed by an update", File.ReadAllText(Path.Combine(_root, "moved", "data", "a.bin")));
        Assert.Equal("original", Directory.EnumerateFiles(Path.Combine(_root, "store"), "a.bin", SearchOption.AllDirectories).Select(File.ReadAllText).Single());
    }

    [Fact]
    public void With_its_game_somewhere_else_and_cut_while_it_came_out_it_can_be_finished()
    {
        ModInstaller In(string top) => new(Path.Combine(_root, top), Path.Combine(_root, "store"));
        Write("m/data/a.bin", "mod");
        var (before, mod) = (Snapshot(), In("game").Install("X", Unpacked("m")));
        File.Delete(Path.Combine(Game, "data", "a.bin"));
        Write("game/data/a.bin.omnikami", "orig"); // all that there is of it
        Directory.Move(Game, Path.Combine(_root, "moved"));
        Assert.Empty(In("moved").Uninstall(mod.Id));
        Directory.Move(Path.Combine(_root, "moved"), Game);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void A_mod_is_known_and_removed_from_whichever_program_of_the_game()
    {
        ModInstaller From(string folder, string top = "game") => new(Path.Combine(_root, top, folder), Path.Combine(_root, "store"), root: Path.Combine(_root, top));
        Write("game/data/dxgi.dll", "original");
        var before = Snapshot();
        Write("m/dxgi.dll", "mod");
        Write("m/sharp.ini", "mod");
        var mod = From("data").Install("Sharp", Unpacked("m"), modId: "sharp");
        var other = From("other");
        Directory.CreateDirectory(Path.Combine(Game, "other"));
        Assert.Equal(["sharp"], other.Present([Sharp]));
        Assert.Empty(From("").Found([Sharp with { Into = "data" }]));
        Assert.Contains("Choca con «Sharp»", Assert.Throws<ModException>(() => From("").Install("Otro", Unpacked("m"), "data")).Message);
        var twin = other.Install("Otro", Unpacked("m")); // the same name in another folder is another file

        // Steam can take the whole game to another disk.
        Directory.Move(Game, Path.Combine(_root, "moved"));
        Assert.Empty(From("other", "moved").Uninstall(mod.Id));
        Assert.Empty(From("data", "moved").Uninstall(twin.Id));
        Directory.Move(Path.Combine(_root, "moved"), Game);
        Assert.Equal(before, Snapshot());
    }

    [Theory]
    [InlineData(true, true, "game/data")]
    [InlineData(true, false, "game/data")] // the disk was not there, or Steam was writing its files, when SoraKami started
    [InlineData(false, true, "game/data")]
    [InlineData(true, false, "game")] // and the last thing open was another program of the game
    [InlineData(false, false, "game")]
    [InlineData(true, true, "demo")] // with a program called the same
    [InlineData(false, false, "demo")]
    public void It_goes_out_of_where_it_went_in_whatever_is_known_today(bool then, bool today, string open)
    {
        ModInstaller From(string folder, bool known) => new(Path.Combine(_root, folder), Path.Combine(_root, "store"), root: known ? Game : null);
        Write("demo/Game.exe", "demo");
        var before = Snapshot();
        Write("m/a.bin", "mod");
        Write("m/fix.dll", "mod");
        foreach (var byHand in new[] { false, true })
        {
            var mod = From("game/data", then).Install("X", Unpacked("m"));
            if (open == "game/data") Assert.Contains("Choca con «X»", Assert.Throws<ModException>(() => From(open, today).Install("Y", Unpacked("m"))).Message);
            if (byHand) foreach (var file in new[] { "a.bin", "fix.dll" }) File.Delete(Path.Combine(Game, "data", file));
            Assert.Empty(From(open, today).Uninstall(mod.Id));
            Assert.Equal(before, Snapshot());
            Assert.Single(Directory.GetFileSystemEntries(Path.Combine(_root, "demo")));
        }
    }

    [Fact]
    public void With_its_disk_out_a_mod_is_neither_taken_out_of_another_game_nor_forgotten()
    {
        var (before, demo) = (Snapshot(), Write("demo/Game.exe", "demo")); // called the same, and the last one open
        Write("m/data/a.bin", "modded");
        Write("m/b.bin", "new");
        var mod = _mods.Install("X", Unpacked("m"));
        var record = Path.Combine(_root, "store", mod.Id, "mod.json");
        var last = new ModInstaller(Path.Combine(_root, "demo"), Path.Combine(_root, "store"));
        SafeFile.Write(record, mod with { Folder = "B:\\Games\\Game" }); // the card is out
        Assert.Contains("disco", Assert.Throws<ModException>(() => last.Uninstall(mod.Id)).Message);
        Assert.Empty(last.Uninstall(last.Install("X", Unpacked("m")).Id)); // which can have it too
        Assert.Equal(demo, Assert.Single(Directory.GetFileSystemEntries(Path.Combine(_root, "demo"))));
        SafeFile.Write(record, mod); // it is back in
        Assert.Empty(last.Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void A_mod_of_a_game_that_is_no_longer_there_leaves_the_list_and_nothing_else()
    {
        var demo = Write("demo/Game.exe", "demo");
        Write("m/data/a.bin", "modded");
        var mod = _mods.Install("X", Unpacked("m"));
        Directory.Delete(Game, recursive: true); // the player has taken it out of the console
        var last = new ModInstaller(Path.Combine(_root, "demo"), Path.Combine(_root, "store"));
        Assert.Empty(last.Uninstall(mod.Id));
        Assert.Equal(demo, Assert.Single(Directory.GetFileSystemEntries(Path.Combine(_root, "demo"))));
        Assert.Empty(last.Installed());
    }

    [Theory, InlineData(true), InlineData(false)] // the console died half way
    public void Nor_is_one_from_before_v0_1_5_with_its_disk_out(bool complete)
    {
        var (before, demo) = (Snapshot(), Write("demo/Game.exe", "demo"));
        Write("m/data/a.bin", "modded");
        var mod = _mods.Install("X", Unpacked("m"));
        SafeFile.Write(Path.Combine(_root, "store", mod.Id, "mod.json"), mod with { Folder = null, Way = null, Complete = complete }); // that is how they were written
        Directory.Move(Game, Path.Combine(_root, "out"));
        Assert.Contains("disco", Assert.Throws<ModException>(() => new ModInstaller(Path.Combine(_root, "demo"), Path.Combine(_root, "store")).Uninstall(mod.Id)).Message);
        Assert.Equal(demo, Assert.Single(Directory.GetFileSystemEntries(Path.Combine(_root, "demo"))));
        Directory.Move(Path.Combine(_root, "out"), Game); // it is back in
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
    }

    [Theory]
    [InlineData("")]
    [InlineData("bin")]
    public void One_that_does_not_say_where_it_went_in_is_looked_for(string folder)
    {
        Write("game/a/fix.ini", "of the game, with the same name");
        Write("game/a/fix/a.dll", "of the game, with the same name");
        var before = Snapshot();
        Write("m/fix/a.dll", "mod");
        Write("m/fix.ini", "mod");
        var mod = new ModInstaller(Path.Combine(Game, folder), Path.Combine(_root, "store"), root: Game);
        Directory.CreateDirectory(Path.Combine(Game, folder));
        var put = mod.Install("X", Unpacked("m"));
        SafeFile.Write(Path.Combine(_root, "store", put.Id, "mod.json"), put with { Folder = null }); // as it was written before v0.1.5
        Assert.Empty(new ModInstaller(Path.Combine(Game, "data"), Path.Combine(_root, "store"), root: Game).Uninstall(put.Id));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void One_from_before_v0_1_5_that_was_left_half_way_is_taken_out_of_the_game_and_of_nowhere_else()
    {
        Write("game/of the player/new.bin", "new"); // a copy that has nothing to do with it
        var before = Snapshot();
        Write("m/data/a.bin", "modded");
        Write("m/new.bin", "new");
        var mod = _mods.Install("X", Unpacked("m"));
        SafeFile.Write(Path.Combine(_root, "store", mod.Id, "mod.json"), mod with { Folder = null, Way = null, Complete = false, Whole = false });
        Write("game/data/a.bin", "mod"); // cut in half,
        File.Delete(Path.Combine(Game, "new.bin")); // and this one not even that
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void But_when_the_game_is_known_to_be_that_one_the_original_goes_back()
    {
        var before = Snapshot();
        Write("m/data/a.bin", "modded");
        var mod = _mods.Install("X", Unpacked("m"));
        SafeFile.Write(Path.Combine(_root, "store", mod.Id, "mod.json"), mod with { Folder = null, Way = null });
        File.Delete(Path.Combine(Game, "data", "a.bin")); // the player has tried to take it out by hand
        Assert.Empty(new ModInstaller(Game, Path.Combine(_root, "store"), root: Game).Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Also_when_the_game_open_last_has_files_with_the_same_names()
    {
        var (before, demo) = (Snapshot(), Write("demo/data/a.bin", "of the demo"));
        Write("m/data/a.bin", "modded");
        var mod = _mods.Install("X", Unpacked("m"));
        SafeFile.Write(Path.Combine(_root, "store", mod.Id, "mod.json"), mod with { Folder = null, Way = null });
        Assert.Empty(new ModInstaller(Path.Combine(_root, "demo"), Path.Combine(_root, "store"), root: Game).Uninstall(mod.Id));
        Assert.Equal((before["Nioh3.exe"], "original", "of the demo"), (Snapshot()["Nioh3.exe"], Snapshot()[Path.Combine("data", "a.bin")], File.ReadAllText(demo)));
    }

    [Fact]
    public void One_that_was_never_finished_is_not_looked_for()
    {
        Write("m/a.bin", "mod");
        var mod = _mods.Install("X", Unpacked("m"));
        SafeFile.Write(Path.Combine(_root, "store", mod.Id, "mod.json"), mod with { Folder = null, Complete = false });
        File.Delete(Path.Combine(Game, "a.bin"));
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Equal("original", Snapshot()[Path.Combine("data", "a.bin")]); // of the game, with the same name
    }

    [Fact]
    public void A_game_that_is_not_where_it_was_said_to_be_counts_from_its_program()
    {
        var before = Snapshot();
        Write("m/fix.dll", "mod");
        Assert.Null(new ModInstaller(Game, Path.Combine(_root, "store"), root: Path.Combine(_root, "elsewhere")).Install("X", Unpacked("m")).Way);
        Assert.Empty(_mods.Uninstall(_mods.Installed().Single().Id));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void One_whose_files_are_gone_leaves_the_list()
    {
        Write("m/fix.dll", "mod");
        var mod = _mods.Install("X", Unpacked("m"));
        SafeFile.Write(Path.Combine(_root, "store", mod.Id, "mod.json"), mod with { Folder = null });
        File.Delete(Path.Combine(Game, "fix.dll"));
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Empty(_mods.Installed());
    }

    [Fact]
    public void Removing_can_be_repeated_if_it_was_interrupted()
    {
        Write("m/data/a.bin", "modded");
        var mod = _mods.Install("X", Unpacked("m"));
        Write("game/data/a.bin", "original");
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Empty(_mods.Installed());
    }

    [Fact]
    public void What_the_player_adjusted_is_never_lost()
    {
        Write("m/fix.ini", "default");
        var first = _mods.Install("X", Unpacked("m"));
        Write("game/fix.ini", "mine"); // many mods are adjusted in their own file
        Assert.Equal(["fix.ini"], _mods.Uninstall(first.Id));
        var second = _mods.Install("X", Unpacked("m"));
        Assert.Equal("default", Snapshot()["fix.ini"]);
        Assert.Empty(_mods.Uninstall(second.Id));
        Assert.Equal("mine", Snapshot()["fix.ini"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"Id\":")]
    public void A_damaged_record_does_not_hide_the_others(string text)
    {
        Write("m/b.dll", "b");
        _mods.Install("X", Unpacked("m"));
        Write("store/broken/mod.json", text);
        Assert.Equal("X", _mods.Installed().Single().Name);
        Assert.Equal(1, _mods.Damaged);
    }

    [Fact]
    public void Refuses_two_mods_that_bring_the_same_file()
    {
        Write("m/dxgi.dll", "one");
        Write("n/DXGI.dll", "two");
        _mods.Install("OptiScaler", Unpacked("m"));
        Assert.Contains("OptiScaler", Assert.Throws<ModException>(() => _mods.Install("Otro", Unpacked("n"))).Message);
    }

    [Fact]
    public void Never_copies_programs_and_says_which_ones()
    {
        Write("m/Nioh3.exe", "virus");
        Write("m/setup.bat", "virus");
        Assert.Contains("instalador", Assert.Throws<ModException>(() => _mods.Install("x", Unpacked("m"))).Message);
        Write("m/a.dll", "mod");
        Assert.Equal(2, _mods.Install("x", Unpacked("m")).Skipped!.Count);
        Assert.Equal("game", Snapshot()["Nioh3.exe"]);
        Assert.False(Snapshot().ContainsKey("setup.bat"));
    }

    [Theory]
    [InlineData("Nioh3.exe.")]
    [InlineData("Nioh3.exe ")]
    [InlineData("./Nioh3.exe")]
    [InlineData("data/..//Nioh3.exe. .")]
    public void A_program_in_disguise_is_still_a_program(string target)
    {
        var before = Snapshot();
        Write("m/data.bin", "evil");
        Assert.Contains("instalador", Assert.Throws<ModException>(() => _mods.Install("X", Unpacked("m"), rename: new Dictionary<string, string> { ["data.bin"] = target })).Message);
        Assert.Equal(before, Snapshot());
    }

    [Theory]
    [InlineData("OptiScaler.dll", "", "dxgi.dll")]
    [InlineData("My mod/optiscaler.DLL", "", "dxgi.dll")]
    [InlineData("OptiScaler.dll", "plugins", "plugins/dxgi.dll")]
    [InlineData("a/winmm.dll,a/OptiScaler.dll", "", "dxgi.dll,winmm.dll")]
    [InlineData("a/winmm.dll,a/OptiScaler.dll,b/x.bin", "", "b/x.bin,dxgi.dll,winmm.dll")]
    [InlineData("a/Old.bin,b.bin", "", "a/new.bin,b.bin")]
    public void Renames_what_the_mod_needs_renamed(string files, string into, string goes)
    {
        var before = Snapshot();
        foreach (var f in files.Split(',')) Write($"m/{f}", "mod");
        var mod = _mods.Install("x", Unpacked("m"), into, new Dictionary<string, string> { ["OptiScaler.dll"] = "dxgi.dll", [@"a\old.bin"] = "a/new.bin" });
        Assert.Equal(goes.Split(','), Snapshot().Keys.Except(before.Keys).Select(f => f.Replace('\\', '/')).Order(StringComparer.Ordinal));
        _mods.Uninstall(mod.Id);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Never_writes_outside_the_game()
    {
        Write("m/a.txt", "x");
        Assert.Throws<ModException>(() => _mods.Install("x", Unpacked("m"), "../fuera"));
        Assert.False(Directory.Exists(Path.Combine(_root, "fuera")));
        Assert.Contains("nombre no permitido", Assert.Throws<ModException>(() => _mods.Install("x", Unpacked("m"), rename: new Dictionary<string, string> { ["a.txt"] = "Nioh3.exe:a.txt" })).Message);
    }

    [Fact]
    public void Refuses_links()
    {
        Directory.CreateDirectory(Unpacked("m"));
        try { File.CreateSymbolicLink(Path.Combine(Unpacked("m"), "a.dll"), "/etc/hostname"); }
        catch (IOException) when (OperatingSystem.IsWindows()) { return; } // Windows keeps links for administrators and developers
        Assert.Throws<ModException>(() => _mods.Install("x", Unpacked("m")));
    }

    private static ModInfo Known(string id, string? into, params string[] files) => new(id, id, "x", "https://example.com", files, Into: into);

    /// <summary>The ones that it did not put there, with their files as seen from the program.</summary>
    private string[] Found(params ModInfo[] known) => [.. _mods.Found(known).Select(m => $"{m.Name}: {string.Join(" ", m.Files.Select(f => Path.GetRelativePath(Game, f).Replace('\\', '/')))}")];

    [Fact]
    public void Notices_mods_put_by_hand()
    {
        Write("game/dinput8.dll", "x");
        Write("game/smooth.ini", "x");
        Write("game/plugins/tool.cfg", "x");
        Write("game/dxgi.dll", "x");
        Write("game/other.asi", "x");
        ModInfo[] known = [Smooth, Known("tool", "plugins", "tool.cfg"), Known("absent", null, "dxgi.dll", "absent.ini"), Known("door", null, "dxgi.dll")];
        // "absent" and "door": the door alone does not say who came in.
        Assert.Equal(["smooth: smooth.ini dinput8.dll", "tool: plugins/tool.cfg", "dxgi.dll: dxgi.dll", "other: other.asi"], Found(known));
        Assert.Equal(["smooth", "tool", "dxgi.dll", "other.asi"], _mods.NamesByHand(known));
    }

    [Fact]
    public void Knows_which_ones_are_there_whoever_put_them()
    {
        foreach (var f in new[] { "dxgi.dll", "sharp.ini", "winmm.dll" }) Write($"game/{f}", "x");
        Put("Smooth", "dinput8.dll", "smooth.ini");
        Assert.Equal(["smooth", "sharp"], _mods.Present([Smooth, Fix, Sharp]));
    }

    [Fact]
    public void A_mod_that_nothing_loads_is_not_there()
    {
        Write("game/smooth.ini", "x");
        Write("game/mssmp3.asi", "x"); // sound of an old game
        Assert.Empty(Found(Smooth));
        Write("game/winmm.dll", "x"); // the same mod, with its door under another name
        Assert.Equal(["smooth: smooth.ini winmm.dll", "mssmp3: mssmp3.asi"], Found(Smooth));
        Assert.Empty(_mods.Found([Smooth])[0].Unsure);
        Write("game/version.dll", "x"); // or this one
        Assert.Equal(["version.dll", "winmm.dll"], _mods.Found([Smooth])[0].Unsure.Select(f => Path.GetFileName(f)).Order());
    }

    [Fact]
    public void A_removed_mod_does_not_come_back_as_put_by_hand()
    {
        var mod = Put("Smooth", "dinput8.dll", "smooth.ini");
        Write("game/smooth.ini", "adjusted");
        Assert.Equal(["smooth.ini"], _mods.Uninstall(mod.Id));
        Assert.Empty(Found(Smooth));
        Write("game/dinput8.dll", "another mod"); // its door is somebody else's now
        Assert.Null(Assert.Single(_mods.Found([Smooth])).Mod);
    }

    [Fact]
    public void A_mod_put_back_by_hand_is_there_again()
    {
        var known = Known("smooth", null, "dinput8.dll", "smooth.asi", "smooth.ini");
        var mod = Put("Smooth", "dinput8.dll", "smooth.asi", "smooth.ini");
        Write("game/smooth.ini", "adjusted");
        _mods.Uninstall(mod.Id);
        Write("game/dinput8.dll", "x");
        Write("game/smooth.asi", "x"); // with the settings that had stayed behind
        Assert.Equal("smooth", Assert.Single(_mods.Found([known])).Mod?.Id);
        File.Delete(Path.Combine(_root, "game/smooth.asi"));
        Write("game/smooth.ini", "x"); // or all of it as it came, for a mod that has nothing else
        Assert.Equal("smooth", Assert.Single(_mods.Found([Smooth])).Mod?.Id);
    }

    [Fact]
    public void A_mod_does_not_come_in_through_the_door_of_another()
    {
        foreach (var f in new[] { "smooth.ini", "dxgi.dll", "sharp.ini" }) Write($"game/{f}", "x"); // smooth lost its door
        Assert.Equal("sharp", Assert.Single(_mods.Found([Smooth, Sharp])).Mod?.Id);
        Assert.Empty(_mods.Ask(Profile(Smooth, Fix with { ConflictsWith = ["smooth"] }, Sharp), Clean, Archive("dinput8.dll", "fix.ini"), Fix with { ConflictsWith = ["smooth"] }));

        Write("game/winmm.dll", "x"); // free, but its own door is now of a mod from here
        Put("Fix", "dinput8.dll", "fix.ini");
        Assert.DoesNotContain(_mods.Found([Smooth, Fix, Sharp]), m => m.Mod?.Id == "smooth");
    }

    [Fact]
    public void Files_written_in_another_way_are_the_same_files()
    {
        Put("Smooth", "dinput8.dll", "smooth.ini");
        Assert.Empty(Found(Known("smooth", ".", "./dinput8.dll", "a/../Smooth.ini")));
    }

    private string Archive(params string[] files)
    {
        var path = Path.Combine(_root, $"{Guid.NewGuid():N}.zip");
        using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        foreach (var f in files) zip.CreateEntry(f).Open().Dispose();
        return path;
    }
    private static readonly AntiCheatVerdict Clean = new(false, "");
    private static GameProfile Profile(params ModInfo[] mods) => GameProfile.Generic("Nioh", "Nioh3.exe", 1) with { Mods = mods };
    private static readonly ModInfo Smooth = Known("smooth", null, "dinput8.dll", "smooth.ini"), Fix = Known("fix", null, "dinput8.dll", "fix.ini") with { ConflictsWith = ["smooth", "sharp"] },
        Sharp = Known("sharp", null, "dxgi.dll", "sharp.ini");

    [Fact]
    public void Asks_only_when_there_is_something_to_know()
    {
        var game = Profile(Smooth, Fix, Sharp);
        Assert.Empty(_mods.Ask(game, Clean, Archive("Fix 1.0/dinput8.dll", "Fix 1.0/fix.ini"), Fix));
        Assert.Contains("¿Seguro que es para Nioh?", Assert.Single(_mods.Ask(game, Clean, Archive("a.pak"), null)));
        // Everything at once: a second press must not hide a reason.
        Write("game/dinput8.dll", "mine");
        var all = _mods.Ask(game, new(false, "Quizá lleva antitrampas."), Archive("Any/dinput8.dll", "Any/readme.txt"), null);
        Assert.Equal(3, all.Count);
        Assert.Contains("otro mod, que pusiste a mano (dinput8.dll)", all[2]);
        // However it is written, it is the same file for Windows.
        foreach (var name in new[] { "./dinput8.dll", "x/./dinput8.dll", "//x//dinput8.dll", ".\\DINPUT8.dll" })
            Assert.Contains("Ocupará el sitio de otro mod", _mods.Ask(game, Clean, Archive(name), null)[1]);
    }

    [Fact]
    public void Says_that_it_brings_code()
    {
        var game = Profile(Smooth);
        Assert.EndsWith("¿Seguro que es para Nioh? Trae código, no solo datos (dxgi.dll, fix.asi y other.dll): instálalo solo si te fías de quien lo hizo.",
            Assert.Single(_mods.Ask(game, Clean, Archive("dxgi.dll", "fix.asi", "sub/OTHER.dll", "sub/other.dll", "a.bin"), null)), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("(main.lua)", Assert.Single(_mods.Ask(game, Clean, Archive("Mine/scripts/main.lua"), null)));
        Assert.DoesNotContain("código", Assert.Single(_mods.Ask(game, Clean, Archive("a.pak"), null)));
        // The one of a recommended one is known. Whatever else came in the download is not, and the game would load it too.
        Assert.Contains("también código que no esperaba (winmm.dll)", Assert.Single(_mods.Ask(game, Clean, Archive("dinput8.dll", "smooth.ini", "winmm.dll", "helper.dll"), Smooth)));

        // Anybody can put on Nexus one with the name of a recommended one.
        Assert.Empty(_mods.Ask(game, Clean, Archive("a.pak"), null, ofThisGame: true));
        Assert.Contains("código, no solo datos (dinput8.dll, helper.dll y x.addon64)", Assert.Single(_mods.Ask(game, Clean, Archive("dinput8.dll", "smooth.ini", "helper.dll", "x.addon64"), Smooth, ofThisGame: true)));
    }

    [Fact]
    public void A_rival_put_by_hand_can_be_replaced_or_has_to_go_first()
    {
        var game = Profile(Smooth, Fix, Sharp);
        var fix = Archive("dinput8.dll", "fix.ini");
        Write("game/dinput8.dll", "mine");
        Write("game/smooth.ini", "mine");
        Assert.Contains("Ocupará el sitio de smooth", Assert.Single(_mods.Ask(game, Clean, fix, Fix))); // same door: the other one stops working
        Write("game/dxgi.dll", "mine");
        Write("game/sharp.ini", "mine");
        Assert.Contains("junto a sharp. Quita ese primero", Assert.Throws<ModException>(() => _mods.Ask(game, Clean, fix, Fix)).Message);
    }

    [Fact]
    public void Refuses_before_asking()
    {
        var game = Profile(Smooth, Fix, Sharp);
        var fix = Archive("dinput8.dll", "fix.ini");
        Assert.Contains("expulsar", Assert.Throws<ModException>(() => _mods.Ask(game, new(true, "Te podrían expulsar."), fix, Fix)).Message);
        Assert.Contains("instalador", Assert.Throws<ModException>(() => _mods.Ask(game, Clean, Archive("setup.exe", "readme.txt"), null)).Message);
        Assert.Equal("El archivo no trae ningún mod.", Assert.Throws<ModException>(() => _mods.Ask(game, Clean, Archive("readme.txt"), null)).Message);
        Assert.Contains("salir de la carpeta", Assert.Throws<ModException>(() => _mods.Ask(game, Clean, Archive("../../x.dll", "y.dll"), null)).Message);
        Assert.Contains("Cierra el juego", Assert.Throws<ModException>(() => new ModInstaller(Game, Path.Combine(_root, "store"), () => true).Ask(game, Clean, fix, Fix)).Message);
        Put("Sharp", "dxgi.dll", "sharp.ini");
        Assert.Contains("junto a Sharp. Quita ese primero", Assert.Throws<ModException>(() => _mods.Ask(game, Clean, fix, Fix)).Message);
        Assert.Contains("Choca con «Sharp»", Assert.Throws<ModException>(() => _mods.Ask(game, Clean, Archive("DXGI.dll"), null)).Message);
    }

    [Fact]
    public void What_it_would_not_know_how_to_put_is_not_put()
    {
        ModException Refused(params string[] files) => Assert.Throws<ModException>(() => _mods.Ask(Profile(), Clean, Archive(files), null));
        Assert.StartsWith("Trae otros archivos comprimidos.", Refused("Black.zip", "Red.7z", "readme.txt").Message);
        Assert.StartsWith("Trae opciones para elegir", Refused("fomod/ModuleConfig.xml", "00 Core/a.bin", "10 Extra/b.bin").Message);
        Assert.StartsWith("Trae 2 versiones", Refused("X/FOMOD/moduleconfig.xml", "X/A/dxgi.dll", "X/B/dxgi.dll").Message); // that much it does know
        Assert.Equal("El archivo no trae ningún mod.", Refused("fomod/info.xml", "fomod/logo.bmp").Message);
        PutArchive("X", "fomod/info.xml", "a.bin", "extra.zip"); // only its name and who made it
        Assert.Equal(["a.bin", "extra.zip"], Snapshot().Keys.Where(f => !f.StartsWith("data") && f != "Nioh3.exe").Order());
    }

    [Fact]
    public void The_question_and_the_copy_agree_on_where_the_files_go()
    {
        Directory.CreateDirectory(Path.Combine(Game, "data"));
        foreach (var files in new[] { new[] { "My mod/v2/x.dll", "My mod/v2/sub/y.bin" }, ["data/x.dll"], ["x.dll", "sub/y.bin"], ["MOD/a.dll", "mod/b.dll"] })
        {
            var archive = Archive(files);
            var dir = Path.Combine(_root, Guid.NewGuid().ToString("N"));
            ModArchive.Extract(archive, dir);
            var mod = _mods.Install("X", dir);
            foreach (var f in mod.Files) // each one is taken now, so asking again has to find it
                Assert.Contains(f.Path, Assert.Throws<ModException>(() => _mods.Ask(Profile(), Clean, Archive([.. files.Where(n => n.EndsWith(Path.GetFileName(f.Path))), .. files]), null)).Message);
            _mods.Uninstall(mod.Id);
        }
    }

    /// <summary>Asks and installs, as the screen does.</summary>
    private InstalledMod PutArchive(string name, params string[] files)
    {
        var (archive, unpacked) = (Archive(files), Path.Combine(_root, "unpack", name));
        _mods.Ask(Profile(), Clean, archive, null);
        ModArchive.Extract(archive, unpacked);
        return _mods.Install(name, unpacked);
    }

    [Fact]
    public void The_notes_of_a_mod_are_not_for_the_game()
    {
        var before = Snapshot();
        string[] notes = ["README.txt", "x/Read me first.txt", "LÉEME.txt", "readme", "readme.html", "License.txt", "LICENCE", "Changelog.txt", "change log v2.txt", "credits.txt", "Install instructions.txt", "INSTRUCCIONES.txt",
            "how to install.txt", "EXTRACT_TO_GAME_FOLDER", "!! README_EXTRACT ALL FILES TO GAME FOLDER !!.txt", "notes.md", "Guide.pdf", "Nexus.url", "modinfo.ini", "Preview.png", "screenshot_2.jpg"];
        string[] own = ["fix.asi", "fix.ini", "enabled.txt", "mods.txt", "textures/wall.png", "ui/item_preview.png", "ui/install.html", "x/readme/a.dat", "info.ini"];
        string[] Of(int mod) => [.. own.Select(f => f.Replace(".", $"{mod}."))];
        PutArchive("One", [.. notes, .. Of(1)]);
        PutArchive("Two", [.. notes, .. Of(2)]); // no two mods with a readme could be together
        Assert.Equal(Of(1).Concat(Of(2)).Order(), New(before));
    }

    [Theory]
    [InlineData("README.txt,My mod/fix.asi,My mod/fix.ini", "fix.asi,fix.ini")] // it still comes wrapped
    [InlineData("modinfo.ini,screenshot.png,natives/stm/x.tex", "natives/stm/x.tex")]
    public void And_do_not_change_where_the_rest_goes(string files, string goes)
    {
        var before = Snapshot();
        PutArchive("X", files.Split(','));
        Assert.Equal(goes.Split(',').Order(), New(before));
    }

    [Fact]
    public void Its_own_mods_are_not_taken_for_somebody_elses()
    {
        Assert.Empty(Found(Smooth));
        Put("Smooth", "dinput8.dll", "smooth.ini");
        Assert.Empty(Found(Smooth));
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "CreateHardLinkW")] private static extern bool WindowsLink(string name, string file, nint _);
    [DllImport("libc", EntryPoint = "link")] private static extern int UnixLink(string file, string name);

    [Fact]
    public void A_file_that_is_also_somewhere_else_does_not_change_there()
    {
        // What Vortex puts in a game is another name for a file of its own.
        var (theirs, inGame) = (Write("vortex/a.bin", "theirs"), Path.Combine(Game, "a.bin"));
        Assert.True(OperatingSystem.IsWindows() ? WindowsLink(inGame, theirs, 0) : UnixLink(theirs, inGame) == 0);
        Write("m/a.bin", "modded");
        var mod = _mods.Install("X", Unpacked("m"));
        Assert.Equal(("modded", "theirs"), (File.ReadAllText(inGame), File.ReadAllText(theirs)));
        _mods.Uninstall(mod.Id);
        Assert.Equal(("theirs", "theirs"), (File.ReadAllText(inGame), File.ReadAllText(theirs)));
    }

    [Fact]
    public void Installing_over_one_put_by_hand_gives_it_back()
    {
        Write("game/dinput8.dll", "mine");
        Write("m/dinput8.dll", "new");
        var before = Snapshot();
        _mods.Uninstall(_mods.Install("Smooth", Unpacked("m")).Id);
        Assert.Equal(before, Snapshot());
    }
}
