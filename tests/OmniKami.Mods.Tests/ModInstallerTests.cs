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
}
