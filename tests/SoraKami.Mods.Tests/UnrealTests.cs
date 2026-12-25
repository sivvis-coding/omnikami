using System.Diagnostics;
using SoraKami.Games;

namespace SoraKami.Mods.Tests;

public class UnrealTests : InFolder
{
    private const string Program = "Proj/Binaries/Win64/", Paks = "Proj/Content/Paks/";
    private static readonly AntiCheatVerdict Clean = new(false, "");
    private string Store => Path.Combine(_root, "store");

    public UnrealTests()
    {
        foreach (var file in new[] { $"{Program}Proj-Win64-Shipping.exe", $"{Paks}pakchunk0.pak", "Engine/Binaries/x.bin", "Proj.exe" }) Write($"game/{file}", "game");
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
    private ModInstaller Mods(string top = "game", bool known = true) => new(Path.Combine(_root, top, Program), Store, root: known ? Path.Combine(_root, top) : null);
    private string Archive(params string[] files)
    {
        var path = Path.Combine(_root, $"{Guid.NewGuid():N}.zip");
        using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        foreach (var f in files)
        {
            using var to = new StreamWriter(zip.CreateEntry(f).Open());
            to.Write($"mod {f}");
        }
        return path;
    }
    /// <summary>Asks and installs, as the screen does.</summary>
    private InstalledMod Put(ModInstaller mods, string[] files, string? choice = null, string name = "X")
    {
        var archive = Archive(files);
        mods.Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1), Clean, archive, null, choice);
        var unpacked = Path.Combine(_root, "unpack", Guid.NewGuid().ToString("N"));
        ModArchive.Extract(archive, unpacked);
        return mods.Install(name, unpacked, choice: choice);
    }
    /// <summary>Everything in the game, also the folders.</summary>
    private Dictionary<string, string> Snapshot(string top = "game") => Directory.EnumerateFileSystemEntries(Path.Combine(_root, top), "*", SearchOption.AllDirectories)
        .ToDictionary(f => Path.GetRelativePath(Path.Combine(_root, top), f).Replace('\\', '/'), f => File.Exists(f) ? File.ReadAllText(f) : "");
    private string[] New(Dictionary<string, string> before) => [.. Snapshot().Where(f => f.Value.Length > 0 && !before.ContainsKey(f.Key)).Select(f => f.Key).Order(StringComparer.Ordinal)];

    [Theory]
    // On their own, or in a folder that is only the name of the mod.
    [InlineData("x_P.pak", $"{Paks}~mods/x_P.pak")]
    [InlineData("My mod/x_P.PAK", $"{Paks}~mods/x_P.PAK")]
    [InlineData("My mod/v2/x_P.utoc", $"{Paks}~mods/x_P.utoc")]
    // With as much of the path as whoever made it thought of.
    [InlineData("~mods/x_P.pak", $"{Paks}~mods/x_P.pak")]
    [InlineData("My mod/~mods/Sub/x_P.pak", $"{Paks}~mods/Sub/x_P.pak")]
    [InlineData("LogicMods/x.pak", $"{Paks}LogicMods/x.pak")]
    [InlineData("Paks/~mods/x_P.pak", $"{Paks}~mods/x_P.pak")]
    [InlineData("Paks/x_P.pak", $"{Paks}x_P.pak")]
    [InlineData("Content/Paks/~mods/x_P.pak", $"{Paks}~mods/x_P.pak")]
    [InlineData("Proj/Content/Paks/~mods/x_P.pak", $"{Paks}~mods/x_P.pak")]
    [InlineData("My mod/Proj/Content/Paks/x_P.pak", $"{Paks}x_P.pak")]
    [InlineData("Another/Content/Paks/~mods/x_P.pak", $"{Paks}~mods/x_P.pak")] // of another game, and the player wants it here
    [InlineData("Proj/Content/Localization/Game/es/Game.locres", "Proj/Content/Localization/Game/es/Game.locres")]
    [InlineData("Proj/Plugins/Foo/Content/Paks/x.pak", "Proj/Plugins/Foo/Content/Paks/x.pak")]
    [InlineData("Engine/Binaries/ThirdParty/x.dll", "Engine/Binaries/ThirdParty/x.dll")]
    [InlineData("Proj/Binaries/ThirdParty/x.dll", "Proj/Binaries/ThirdParty/x.dll")]
    [InlineData("Binaries/Windows.bin", "Proj/Binaries/Windows.bin")]
    // Next to the program.
    [InlineData("Proj/Binaries/Win64/dxgi.dll", $"{Program}dxgi.dll")]
    [InlineData("dxgi.dll", $"{Program}dxgi.dll")]
    [InlineData("My mod/reshade/x.fx", $"{Program}x.fx")]
    [InlineData("My mod/dlls/x.bin", $"{Program}x.bin")]
    [InlineData("My mod/plugins/x.asi", $"{Program}plugins/x.asi")] // those of the project have each one its folder
    [InlineData("ue4ss/UE4SS.dll", $"{Program}ue4ss/UE4SS.dll")]
    [InlineData("UE4SS v3/ue4ss/Mods/A/Content/x.lua", $"{Program}ue4ss/Mods/A/Content/x.lua")]
    public void Each_file_goes_where_the_game_looks_for_it(string file, string goes)
    {
        var (before, mods) = (Snapshot(), Mods());
        var mod = Put(mods, [file]);
        Assert.Equal([goes], New(before));
        Assert.Empty(mods.Found([]));
        Assert.Empty(mods.NamesByHand([]));
        Assert.False(mods.Installed().Single().Lost);
        Assert.Empty(mods.Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
        Assert.Empty(Directory.GetFileSystemEntries(Store));
    }

    [Theory]
    [InlineData("OptiScaler.dll")]
    [InlineData("Binaries/Win64/OptiScaler.dll")]
    [InlineData("Proj/Binaries/Win64/OptiScaler.dll")]
    public void What_the_mod_needs_renamed_is_renamed_wherever_it_comes(string file)
    {
        var before = Snapshot();
        Write($"m/{file}", "mod");
        Mods().Install("X", Path.Combine(_root, "m"), rename: new Dictionary<string, string> { ["OptiScaler.dll"] = "dxgi.dll" });
        Assert.Equal([$"{Program}dxgi.dll"], New(before));
    }

    [Theory] // that store has it all in a folder called Content, and the program in one that is not Win64
    [InlineData("Content/Proj/Content/Paks/~mods/x_P.pak", "Proj/Content/Paks/~mods/x_P.pak")]
    [InlineData("Content/Proj/Binaries/WinGDK/dxgi.dll", "Proj/Binaries/WinGDK/dxgi.dll")]
    [InlineData("Content/Engine/x.bin", "Engine/x.bin")]
    [InlineData("Proj/Binaries/Win64/dxgi.dll", "Proj/Binaries/WinGDK/dxgi.dll")]
    [InlineData("Proj/Binaries/Win64/ue4ss/a.lua", "Proj/Binaries/WinGDK/ue4ss/a.lua")]
    [InlineData("x_P.pak", "Proj/Content/Paks/~mods/x_P.pak")]
    public void The_games_of_the_Xbox_store_have_other_folders(string file, string goes)
    {
        Write("xbox/Content/Proj/Binaries/WinGDK/Proj-WinGDK-Shipping.exe", "game");
        Write("xbox/Content/Proj/Content/Paks/pakchunk0.pak", "game");
        var before = Snapshot("xbox/Content");
        Put(new(Path.Combine(_root, "xbox/Content/Proj/Binaries/WinGDK"), Store, root: Path.Combine(_root, "xbox/Content")), [file]);
        Assert.Equal([goes], Snapshot("xbox/Content").Where(f => f.Value.Length > 0).Select(f => f.Key).Except(before.Keys));
    }

    [Theory]
    [InlineData("x_P.pak")]
    [InlineData("~Mods/x_P.pak")]
    public void Says_that_it_will_go_in_that_folder(string file) =>
        Assert.EndsWith(" Lo pondré en su carpeta «~mods».", Assert.Single(Mods().Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1), Clean, Archive(file), null)));

    [Fact]
    public void What_comes_with_a_packed_file_stays_with_it_and_a_library_does_not()
    {
        var before = Snapshot();
        Put(Mods(), ["M/a/x_P.pak", "M/a/x_P.ucas", "M/a/x_P.utoc", "M/a/x_P.json", "M/a/dxgi.dll", "M/b.cfg"]);
        Assert.Equal([$"{Program}b.cfg", $"{Program}dxgi.dll", $"{Paks}~mods/a/x_P.json", $"{Paks}~mods/a/x_P.pak", $"{Paks}~mods/a/x_P.ucas", $"{Paks}~mods/a/x_P.utoc"], New(before));
    }

    [Theory] // some mods look for the settings of others there
    [InlineData("x_P.pak System/x.json", "~mods/System/x.json ~mods/x_P.pak")]
    [InlineData("M/x_P.pak M/x_P.ucas M/System/Sub/x.json", "~mods/System/Sub/x.json ~mods/x_P.pak ~mods/x_P.ucas")]
    // In one that is already there.
    [InlineData("Theirs/x_P.pak Theirs/x.json", "~mods/Theirs/x.json ~mods/Theirs/x_P.pak")]
    [InlineData("M/Theirs/x.json", "~mods/Theirs/x.json")]
    [InlineData("Suit/x_P.pak Theirs/x.json", "~mods/Suit/x_P.pak ~mods/Theirs/x.json")]
    // These are not for them.
    [InlineData("x_P.pak dxgi.dll System/x.json", "../../Binaries/Win64/System/x.json ../../Binaries/Win64/dxgi.dll ~mods/x_P.pak")]
    [InlineData("x_P.pak reshade-shaders/x.fx", "../../Binaries/Win64/reshade-shaders/x.fx ~mods/x_P.pak")]
    [InlineData("Theirs/fix.asi Theirs/data.bin", "../../Binaries/Win64/data.bin ../../Binaries/Win64/fix.asi")]
    public void The_folders_that_come_with_a_packed_file_stay_with_it_too(string files, string go)
    {
        Write($"game/{Paks}~mods/Theirs/y_P.pak", "by hand");
        var before = Snapshot();
        var mod = Put(Mods(), files.Split(' '));
        Assert.Equal(go.Split(' ').Select(f => (Paks + f).Replace("Content/Paks/../../", "")).Order(StringComparer.Ordinal), New(before));
        Assert.Empty(Mods().Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void It_goes_out_wherever_the_game_is_now(bool then, bool today)
    {
        var before = Snapshot();
        var mod = Put(Mods(known: then), ["x_P.pak", "dxgi.dll"]);
        Assert.Equal([$"{Program}dxgi.dll", $"{Paks}~mods/x_P.pak"], New(before));
        Directory.Move(Path.Combine(_root, "game"), Path.Combine(_root, "moved"));
        var mods = Mods("moved", today);
        Assert.Empty(mods.Found([]));
        Assert.Contains("Choca con «X»", Assert.Throws<ModException>(() => Put(mods, ["~mods/X_P.pak"])).Message);
        Assert.Empty(mods.Uninstall(mod.Id));
        Assert.Equal(before, Snapshot("moved"));
    }

    [Fact]
    public void One_file_with_the_same_name_does_not_say_where_the_mod_is()
    {
        var before = Snapshot();
        var mod = Put(Mods(known: false), ["Content/a.bin", "fix.ini"]);
        Assert.Equal(["Proj/Content/a.bin", "Proj/fix.ini"], New(before));
        Write($"game/{Program}fix.ini", "by hand");
        Directory.Move(Path.Combine(_root, "game"), Path.Combine(_root, "moved"));
        Assert.Empty(Mods("moved", known: false).Uninstall(mod.Id));
        Assert.Equal([$"{Program}fix.ini"], Snapshot("moved").Keys.Except(before.Keys));
    }

    [Fact]
    public void Two_with_the_same_file_in_different_folders_are_told_apart_by_what_is_in_it()
    {
        var (before, mods) = (Snapshot(), Mods(known: false));
        var higher = Put(mods, ["Binaries/fix.asi"], name: "Higher");
        var beside = Put(mods, ["Win64/fix.asi"], name: "Beside");
        Assert.Equal([$"{Program}fix.asi", "Proj/Binaries/fix.asi"], New(before));
        Directory.Move(Path.Combine(_root, "game"), Path.Combine(_root, "moved"));
        Assert.Empty(Mods("moved", known: false).Uninstall(higher.Id));
        Assert.Equal([$"{Program}fix.asi"], Snapshot("moved").Keys.Except(before.Keys));
        Assert.Empty(Mods("moved", known: false).Uninstall(beside.Id));
        Assert.Equal(before, Snapshot("moved"));
    }

    [Fact]
    public void One_put_by_hand_comes_back_after_the_one_that_took_its_place()
    {
        Write($"game/{Paks}~mods/x_P.pak", "by hand");
        var (before, mods) = (Snapshot(), Mods());
        var ask = mods.Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1), Clean, Archive("x_P.pak"), null);
        Assert.Equal("No conozco este mod. ¿Seguro que es para G? Lo pondré en su carpeta «~mods».", ask[0]);
        Assert.StartsWith("Ocupará el sitio de otro mod, que pusiste a mano (x_P.pak).", ask[1]);
        var mod = Put(mods, ["x_P.pak"]);
        Assert.All(Directory.EnumerateFiles(Store, "*", SearchOption.AllDirectories), f => Assert.StartsWith(Path.Combine(Store, mod.Id), f));
        Assert.Equal("mod x_P.pak", Snapshot()[$"{Paks}~mods/x_P.pak"]);
        mods.Uninstall(mod.Id);
        Assert.Equal(before, Snapshot());
    }

    [Theory]
    [InlineData("x_P.ucas", $"{Paks}~mods/x_P.ucas")]
    [InlineData("One/Scripts/main.lua", $"{Program}ue4ss/Mods/One/Scripts/main.lua")]
    [InlineData("fix.ini", $"{Program}fix.ini")]
    // However it is written, it is asked about where it lands.
    [InlineData("LogicMods/../dxgi.dll", $"{Program}dxgi.dll")]
    [InlineData("~mods/../dxgi.dll", $"{Program}dxgi.dll")]
    [InlineData("Engine/../fix.asi", $"{Program}fix.asi")]
    public void Says_so_when_it_takes_the_place_of_any_file_of_another_one(string file, string there)
    {
        foreach (var f in new[] { $"{Paks}~mods/x_P.pak", $"{Program}dxgi.dll", $"{Program}fix.asi", $"{Program}ue4ss/UE4SS.dll", there }) Write($"game/{f}", "by hand");
        var (before, mods) = (Snapshot(), Mods());
        var ask = mods.Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1), Clean, Archive(file, "New_P.pak"), null);
        Assert.Contains($"Ocupará el sitio de otro mod, que pusiste a mano ({Path.GetFileName(there)}).", string.Join(" ", ask));
        var mod = Put(mods, [file, "New_P.pak"]);
        Assert.NotEqual("by hand", Snapshot()[there]);
        mods.Uninstall(mod.Id);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void In_other_games_everything_goes_next_to_the_program()
    {
        Write("other/bin/Game.exe", "game");
        var mods = new ModInstaller(Path.Combine(_root, "other/bin"), Store, root: Path.Combine(_root, "other"));
        string[] files = ["Content/x.pak", "Zoom/scripts/main.lua", "a/same.pak", "b/same.pak", "re_chunk_000.pak.patch_001.pak"];
        Put(mods, files);
        Assert.Equal(["Game.exe", .. files], Directory.EnumerateFiles(Path.Combine(_root, "other/bin"), "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Path.Combine(_root, "other/bin"), f).Replace('\\', '/')).OrderBy(f => f != "Game.exe").ThenBy(f => f, StringComparer.Ordinal));
        Assert.False(mods.Installed().Single().Lost);
    }

    [Fact]
    public void One_that_an_older_version_left_next_to_the_program_says_so_and_comes_out()
    {
        var before = Snapshot();
        var mod = Put(Mods(), ["dxgi.dll", "fix.ini"]);
        File.Move(Path.Combine(_root, "game", Program, "fix.ini"), Path.Combine(_root, "game", Program, "fix.pak"));
        SafeFile.Write(Path.Combine(Store, mod.Id, "mod.json"), mod with { Folder = null, Way = null, Files = [.. mod.Files.Select(f => f with { Path = f.Path.Replace(".ini", ".pak") })] });
        Assert.True(Mods().Installed().Single().Lost);
        Assert.Empty(Mods().Uninstall(mod.Id));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Knowing_which_ones_are_there_does_not_read_them() // one can take gigabytes, and this is asked while playing
    {
        var mod = Put(Mods(), ["dxgi.dll", "fix.ini"]);
        SafeFile.Write(Path.Combine(Store, mod.Id, "mod.json"), mod with { ModId = "fix", Folder = null, Way = null }); // as until v0.1.4, that does not say where it is
        using var inUse = new FileStream(Path.Combine(_root, "game", Program, "dxgi.dll"), FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Equal(["fix"], Mods().Present([]));
        Assert.Empty(Mods().NamesByHand([]));
    }

    [Fact]
    public void A_recommended_one_is_known_there_too()
    {
        ModInfo known = new("sharp", "Sharp", "x", "https://example.com", ["Sharp_P.pak", "Sharp_P.utoc"]);
        Write($"game/{Paks}~mods/Sharp_P.pak", "x");
        Assert.Empty(Mods().Present([known]));
        Write($"game/{Paks}~mods/Sharp_P.utoc", "x");
        Assert.Equal(["sharp"], Mods().Present([known]));
        Assert.Equal("Sharp", Assert.Single(Mods().Found([known])).Name);
    }

    [Theory]
    [InlineData("~mods/../../../../x.pak")]
    [InlineData("Engine/../../x.pak")]
    [InlineData("~mods/../../../Binaries/Win64/Proj-Win64-Shipping.exe")]
    public void Nothing_gets_out_of_the_game(string file)
    {
        var before = Snapshot();
        Assert.Throws<ModException>(() => Mods().Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1), Clean, Archive(file), null));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Without_knowing_the_top_of_the_game_it_stays_in_its_project() =>
        Assert.Contains("salir de la carpeta", Assert.Throws<ModException>(() => Put(Mods(known: false), ["Engine/Binaries/x.dll"])).Message);

    [Fact]
    public void Does_not_write_through_a_link()
    {
        Directory.CreateDirectory(Path.Combine(_root, "elsewhere"));
        try { Directory.CreateSymbolicLink(Path.Combine(_root, "game", Paks, "~mods"), Path.Combine(_root, "elsewhere")); }
        catch (IOException) when (OperatingSystem.IsWindows()) { return; } // Windows keeps links for administrators and developers
        Assert.Contains("«~mods» es un enlace", Assert.Throws<ModException>(() => Put(Mods(), ["x_P.pak"])).Message);
        Assert.Throws<ModException>(() => Mods().Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1), Clean, Archive("dxgi.dll", "x_P.pak"), null));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_root, "elsewhere")));
    }

    [Fact]
    public void Does_not_take_out_through_a_link_either()
    {
        var mods = Mods();
        var mod = Put(mods, ["~mods/Sub/x_P.pak"]);
        // The folder went to another disk, or somebody put a link in its place.
        var (inGame, elsewhere) = (Path.Combine(_root, "game", Paks, "~mods"), Path.Combine(_root, "elsewhere"));
        Directory.Move(inGame, elsewhere);
        try { Directory.CreateSymbolicLink(inGame, elsewhere); }
        catch (IOException) when (OperatingSystem.IsWindows()) { return; }
        Assert.Contains("«~mods» es un enlace", Assert.Throws<ModException>(() => mods.Uninstall(mod.Id)).Message);
        Assert.True(File.Exists(Path.Combine(elsewhere, "Sub", "x_P.pak")));
        Directory.Delete(inGame);
        Directory.Move(elsewhere, inGame);
        Assert.Empty(mods.Uninstall(mod.Id));
    }

    // --- what is not for the packed files

    [Theory] // in its own folder, or next to the program
    [InlineData("ue4ss/UE4SS.dll", "ue4ss/Mods/")]
    [InlineData("UE4SS-settings.ini", "Mods/")]
    public void The_mods_for_UE4SS_go_with_the_ones_that_it_has(string ue4ss, string to)
    {
        Write($"game/{Program}{ue4ss}", "loader");
        Write($"game/{Program}{to}mods.txt", "Keybinds : 1");
        foreach (var (files, go) in new[]
        {
            ("Zoom/Scripts/main.lua", "Zoom/Scripts/main.lua Zoom/enabled.txt"),
            ("Zoom/scripts/main.lua Zoom/enabled.txt Zoom/config.lua", "Zoom/config.lua Zoom/enabled.txt Zoom/scripts/main.lua"),
            ("MyMod/Mods/Zoom/Scripts/main.lua MyMod/Mods/shared/Lib/lib.lua", "Zoom/Scripts/main.lua Zoom/enabled.txt shared/Lib/lib.lua"),
            ("ue4ss/Mods/Zoom/dlls/main.dll", "Zoom/dlls/main.dll Zoom/enabled.txt"),
            ("Proj/Binaries/Win64/Mods/Zoom/Scripts/main.lua", "Zoom/Scripts/main.lua Zoom/enabled.txt"),
            ("Zoom/Scripts/main.lua Bloom/Scripts/main.lua", "Bloom/Scripts/main.lua Bloom/enabled.txt Zoom/Scripts/main.lua Zoom/enabled.txt"),
        })
        {
            var (before, mods) = (Snapshot(), Mods());
            var mod = Put(mods, files.Split(' '));
            Assert.Equal(go.Split(' ').Select(f => $"{Program}{to}{f}"), Snapshot().Keys.Except(before.Keys).Where(f => File.Exists(Path.Combine(_root, "game", f))).Order(StringComparer.Ordinal));
            Assert.Empty(mods.Uninstall(mod.Id));
            Assert.Equal(before, Snapshot());
        }
    }

    [Fact]
    public void What_starts_a_mod_for_UE4SS_is_part_of_it_from_the_question()
    {
        Write($"game/{Program}ue4ss/UE4SS.dll", "loader");
        var mods = Mods();
        void Ask(params string[] files) => mods.Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1), Clean, Archive(files), null);
        Assert.StartsWith("Trae dos veces ", Assert.Throws<ModException>(() => Ask("Zoom/Scripts/main.lua", "ue4ss/Mods/Zoom/dlls/main.dll")).Message);
        Put(mods, ["Zoom/Scripts/main.lua"]);
        Assert.Contains("Choca con «X»", Assert.Throws<ModException>(() => Ask("Zoom/dlls/main.dll")).Message);
    }

    [Fact]
    public void Of_two_UE4SS_the_one_in_its_own_folder_is_the_one_that_starts()
    {
        foreach (var f in new[] { "UE4SS.dll", "ue4ss/UE4SS.dll" }) Write($"game/{Program}{f}", "loader");
        var before = Snapshot();
        Put(Mods(), ["Zoom/Scripts/main.lua"]);
        Assert.Equal([$"{Program}ue4ss/Mods/Zoom/Scripts/main.lua"], New(before));
    }

    [Fact]
    public void Without_UE4SS_they_are_not_put_where_nobody_would_look()
    {
        var before = Snapshot();
        Assert.Equal("Es un mod de UE4SS, y no lo encuentro en este juego. Instala antes UE4SS.", Assert.Throws<ModException>(() => Put(Mods(), ["Zoom/Scripts/main.lua"])).Message);
        Assert.Equal(before, Snapshot());
        Assert.Empty(Mods().Found([new("zoom", "Zoom", "x", "https://example.com", ["Zoom/Scripts/main.lua"])])); // one that a game recommends
    }

    [Theory]
    [InlineData("dwmapi.dll ue4ss/Mods/Keybinds/Scripts/main.lua ue4ss/Mods/mods.txt ue4ss/UE4SS.dll")]
    [InlineData("Mods/Keybinds/Scripts/main.lua Mods/mods.txt UE4SS-settings.ini UE4SS.dll dwmapi.dll")]
    public void UE4SS_itself_goes_in_as_it_comes(string files)
    {
        var before = Snapshot();
        Put(Mods(), [.. files.Split(' ').Select(f => $"UE4SS_v3/{f}")]);
        Assert.Equal(files.Split(' ').Select(f => Program + f), New(before));
    }

    [Fact]
    public void Says_when_a_mod_needs_UE4SS()
    {
        const string Needs = "Los mods de «LogicMods» suelen necesitar UE4SS, y no lo encuentro en este juego.";
        IReadOnlyList<string> Ask(params string[] files) => Mods().Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1), Clean, Archive(files), null);
        IReadOnlyList<string> FromNexus(string file) => Mods().Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1), Clean, Archive(file), null, ofThisGame: true);
        Assert.Contains(FromNexus("LogicMods/x.pak"), a => a.StartsWith("Trae código, no solo datos (x.pak)")); // UE4SS runs what is inside
        Assert.Empty(FromNexus("x_P.pak"));
        Assert.Contains(Needs, Ask("LogicMods/x.pak"));
        Assert.DoesNotContain(Needs, Ask("~mods/x.pak"));
        Assert.DoesNotContain(Needs, Ask("Proj/Content/Paks/LogicMods/x.pak", "Proj/Binaries/Win64/ue4ss/UE4SS.dll"));
        Write($"game/{Program}ue4ss/UE4SS.dll", "loader");
        Assert.DoesNotContain(Needs, Ask("LogicMods/x.pak"));
    }

    [Fact]
    public void The_settings_of_the_player_are_not_in_the_game()
    {
        var before = Snapshot();
        foreach (var files in new[] { "WindowsNoEditor/Engine.ini", "Game.ini", "GameUserSettings.ini", "Input.ini", "Scalability.ini", "DeviceProfiles.ini", "Engine.ini setup.exe" })
            Assert.StartsWith("Trae ajustes del motor del juego, y esos no van en su carpeta.", Assert.Throws<ModException>(() => Put(Mods(), files.Split(' '))).Message);
        Assert.Equal(["Engine.ini", "setup.exe"], Put(Mods(), ["Engine.ini", "setup.exe", "x_P.pak", "fix.ini"]).Skipped!.Order());
        Assert.Equal([$"{Program}fix.ini", $"{Paks}~mods/x_P.pak"], New(before));
        Write("other/Game.exe", "game");
        Assert.Empty(Put(new(Path.Combine(_root, "other"), Store), ["Engine.ini"]).Skipped!); // in others it may be anything
    }

    // --- several versions of the same

    private string Say(string program, params string[] names) => string.Join(" | ", Versions.Of(names, Path.Combine(_root, program)).Select(c => $"{c.Name}: {string.Join(" ", c.Files)}"));

    [Theory]
    [InlineData("x_P.pak x_P.ucas y_P.pak", "")]
    [InlineData("a/x_P.pak b/y_P.pak", "")] // nobody can tell
    [InlineData("a/readme.txt b/readme.txt", "")]
    [InlineData("~mods/x.pak LogicMods/x.pak", "")] // the two halves of one
    [InlineData("Black/x_P.pak Black/x_P.utoc Red/X_P.pak Red/x_P.utoc", "Black: Black/x_P.pak Black/x_P.utoc | Red: Red/X_P.pak Red/x_P.utoc")]
    [InlineData("Red/x.pak Red2/x.pak Red2/y.pak", "Red: Red/x.pak | Red2: Red2/x.pak Red2/y.pak")]
    [InlineData("M/Black/~mods/x.pak M/Black/a.txt M/Red/~mods/x.pak M/all.pak", "Black: M/Black/~mods/x.pak M/Black/a.txt M/all.pak | Red: M/Red/~mods/x.pak M/all.pak")]
    [InlineData("~mods/Black/x.pak ~mods/Red/x.pak", "Black: ~mods/Black/x.pak | Red: ~mods/Red/x.pak")]
    [InlineData("A/~mods/x.pak A/LogicMods/y.pak B/~mods/x.pak B/LogicMods/y.pak", "A: A/~mods/x.pak A/LogicMods/y.pak | B: B/~mods/x.pak B/LogicMods/y.pak")]
    // The usual one, and another in its place.
    [InlineData("x.pak y.pak Alt/x.pak", ": x.pak y.pak | Alt: y.pak Alt/x.pak")]
    [InlineData("M/x.pak M/Alt/x.pak", ": M/x.pak | Alt: M/Alt/x.pak")]
    [InlineData("A/1/x.pak A/2/x.pak B/1/x.pak", "A/1: A/1/x.pak | A/2: A/2/x.pak | B: B/1/x.pak")]
    // Two things to choose, each on its own.
    [InlineData("Hair/Red/h.pak Hair/Blond/h.pak Suit/Red/s.pak Suit/Blue/s.pak", "Hair/Blond: Hair/Blond/h.pak | Hair/Red: Hair/Red/h.pak | Suit/Blue: Suit/Blue/s.pak | Suit/Red: Suit/Red/s.pak")]
    public void Knows_when_there_is_something_to_choose(string names, string choices) => Assert.Equal(choices, Say($"game/{Program}", names.Split(' ')));

    [Theory] // in any game
    [InlineData("Steam/winmm.dll Steam/fix.ini GamePass/WINMM.dll GamePass/fix.ini", "GamePass: GamePass/WINMM.dll GamePass/fix.ini | Steam: Steam/winmm.dll Steam/fix.ini")]
    [InlineData("dxgi.dll fix.ini Older/dxgi.dll", ": dxgi.dll fix.ini | Older: fix.ini Older/dxgi.dll")]
    [InlineData("any/dxgi.dll any/d3d11.dll other/dinput8.dll all.ini", "any: any/dxgi.dll any/d3d11.dll all.ini | other: other/dinput8.dll all.ini")]
    [InlineData("dxgi.dll d3d11.dll a/fix.ini b/fix.ini a/x.pak b/x.pak", "")]
    public void Also_when_it_is_the_door_that_is_twice(string names, string choices) => Assert.Equal(choices, Say("other", names.Split(' ')));

    [Fact]
    public void A_recommended_one_goes_in_as_it_comes()
    {
        ModInfo known = new("fix", "Fix", "x", "https://example.com", ["dxgi.dll", "fix.ini"]);
        var archive = Archive("dxgi.dll", "fix.ini", "Older/dxgi.dll");
        Assert.Empty(Mods().Ask(GameProfile.Generic("G", "Proj-Win64-Shipping.exe", 1) with { Mods = [known] }, Clean, archive, known));
        ModArchive.Extract(archive, Path.Combine(_root, "unpack"));
        var before = Snapshot();
        Mods().Install("Fix", Path.Combine(_root, "unpack"), modId: "fix");
        Assert.Equal([$"{Program}dxgi.dll", $"{Program}fix.ini"], New(before));
    }

    [Fact]
    public void Installs_only_the_version_that_was_chosen()
    {
        var (before, mods) = (Snapshot(), Mods());
        string[] files = ["Suit/Black/x_P.pak", "Suit/Red/x_P.pak", "Suit/Red/Long/y_P.pak"];
        Assert.Contains("Trae 2 versiones", Assert.Throws<ModException>(() => Put(mods, files)).Message);
        Assert.Contains("Trae 2 versiones", Assert.Throws<ModException>(() => Put(mods, files, "Blue")).Message);
        var red = Put(mods, files, "Red", "Suit · Red");
        Assert.Equal([$"{Paks}~mods/Long/y_P.pak", $"{Paks}~mods/x_P.pak"], New(before));
        Assert.Contains("Choca con «Suit · Red»", Assert.Throws<ModException>(() => Put(mods, files, "Black")).Message);
        mods.Uninstall(red.Id);
        Put(mods, files, "Black");
        Assert.Equal([$"{Paks}~mods/x_P.pak"], New(before));
    }

    [Fact]
    public void With_too_many_versions_there_is_nothing_to_choose_and_nothing_goes_in()
    {
        string[] names = [.. Enumerable.Range(0, 20_000).Select(i => $"{string.Join('/', Enumerable.Repeat("a", i % 50))}/{i}/x.pak".TrimStart('/'))];
        var clock = Stopwatch.StartNew();
        Assert.Equal(20_000, Versions.Of(names, Path.Combine(_root, "game", Program)).Count);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"{clock.Elapsed}");

        var few = names[..61];
        File.Move(Archive(few), Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "downloads")).FullName, "x.zip"));
        Assert.Null(Assert.Single(DownloadFinder.Others(Path.Combine(_root, "downloads"), GameProfile.Generic("G", "", 1), [], Path.Combine(_root, "game", Program), null)).Choice);
        Assert.Contains("Trae 61 versiones", Assert.Throws<ModException>(() => Put(Mods(), few)).Message);
    }
}
