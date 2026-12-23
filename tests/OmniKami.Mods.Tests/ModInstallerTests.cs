using OmniKami.Mods;

namespace OmniKami.Mods.Tests;

public class ModInstallerTests
{
    private readonly string _root = Directory.CreateTempSubdirectory("fk").FullName;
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
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }
    private string Unpacked(string name) => Path.Combine(_root, name);
    private Dictionary<string, string> Snapshot() => Directory.EnumerateFiles(Game, "*", SearchOption.AllDirectories)
        .ToDictionary(f => Path.GetRelativePath(Game, f), File.ReadAllText);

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

    [Fact]
    public void An_install_cut_half_way_can_be_undone()
    {
        var before = Snapshot();
        Write("m/data/a.bin", "modded");
        Write("m/dxgi.dll", "library");
        var mod = _mods.Install("X", Unpacked("m"));
        // As if the battery had died while copying.
        var record = Path.Combine(_root, "store", mod.Id, "mod.json");
        File.WriteAllText(record, File.ReadAllText(record).Replace("\"Complete\":true", "\"Complete\":false"));
        Write("game/data/a.bin", "mod");
        Write("game/dxgi.dll", "lib");

        Assert.False(_mods.Installed().Single().Complete);
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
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
    public void What_a_removed_mod_left_behind_does_not_become_an_original()
    {
        var before = Snapshot();
        Write("m/fix.ini", "default");
        var first = _mods.Install("X", Unpacked("m"));
        Write("game/fix.ini", "mine"); // many mods are adjusted in their own file
        Assert.Equal(["fix.ini"], _mods.Uninstall(first.Id));
        var second = _mods.Install("X", Unpacked("m"));
        Assert.Empty(_mods.Uninstall(second.Id));
        Assert.Equal(before, Snapshot());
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

    [Fact]
    public void Renames_what_the_mod_needs_renamed()
    {
        Write("m/OptiScaler.dll", "mod");
        var mod = _mods.Install("x", Unpacked("m"), rename: new Dictionary<string, string> { ["OptiScaler.dll"] = "dxgi.dll" });
        Assert.Equal("mod", Snapshot()["dxgi.dll"]);
        _mods.Uninstall(mod.Id);
        Assert.False(Snapshot().ContainsKey("dxgi.dll"));
    }

    [Fact]
    public void Never_writes_outside_the_game()
    {
        Write("m/a.txt", "x");
        Assert.Throws<ModException>(() => _mods.Install("x", Unpacked("m"), "../fuera"));
        Assert.False(Directory.Exists(Path.Combine(_root, "fuera")));
    }

    [Fact]
    public void Refuses_links()
    {
        Directory.CreateDirectory(Unpacked("m"));
        File.CreateSymbolicLink(Path.Combine(Unpacked("m"), "a.dll"), "/etc/hostname");
        Assert.Throws<ModException>(() => _mods.Install("x", Unpacked("m")));
    }

    private static OmniKami.Games.ModInfo Known(string id, string? into, params string[] files) => new(id, id, "x", "https://example.com", files, Into: into);

    [Fact]
    public void Notices_mods_put_by_hand()
    {
        Write("game/dinput8.dll", "x");
        Write("game/Smooth.ini", "x");
        Write("game/plugins/tool.cfg", "x");
        Write("game/dxgi.dll", "x");
        Write("game/other.asi", "x");
        var found = _mods.ByHand([Known("smooth", null, "dinput8.dll", "smooth.ini"), Known("tool", "plugins", "tool.cfg"), Known("absent", null, "dxgi.dll", "absent.ini"), Known("door", null, "dxgi.dll")]);
        // Two files named alike but for their case are two files on Linux, where the tests may run.
        if (OperatingSystem.IsWindows()) Assert.Contains(found, m => m.ModId == "smooth");
        Assert.Contains(found, m => m.ModId == "tool");
        Assert.DoesNotContain(found, m => m.ModId is "absent" or "door"); // the door alone does not say who came in
        var rest = found.Single(m => m.ModId is null).Files;
        Assert.Contains("dxgi.dll", rest);
        Assert.Contains("other.asi", rest);
    }

    [Fact]
    public void Its_own_mods_are_not_taken_for_somebody_elses()
    {
        Write("m/dinput8.dll", "x");
        Write("m/smooth.ini", "x");
        var known = Known("smooth", null, "dinput8.dll", "smooth.ini");
        Assert.Empty(_mods.ByHand([known]));
        _mods.Install("Smooth", Unpacked("m"), modId: "smooth");
        Assert.Empty(_mods.ByHand([known]));
    }

    [Fact]
    public void Notices_the_mods_folder_of_an_Unreal_game()
    {
        Write("ue/P/Binaries/Win64/P.exe", "game");
        Write("ue/P/Content/Paks/pakchunk0.pak", "game");
        var mods = new ModInstaller(Path.Combine(_root, "ue/P/Binaries/Win64"), Path.Combine(_root, "store"));
        Assert.Empty(mods.ByHand([]));
        Write("ue/P/Content/Paks/~mods/sub/Sharp_P.pak", "x");
        Assert.Equal("Sharp_P.pak", Path.GetFileName(Assert.Single(Assert.Single(mods.ByHand([])).Files)));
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
