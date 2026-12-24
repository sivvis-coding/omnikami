using System.IO.Compression;
using SoraKami.Games;
using SoraKami.Mods;

namespace SoraKami.Mods.Tests;

public class FoundModsTests : InFolder
{
    private const string Program = "P/Binaries/Win64", Paks = "P/Content/Paks";
    private readonly ModInstaller _mods;
    private bool _vortex, _open;

    public FoundModsTests()
    {
        Write($"{Program}/P.exe", $"{Paks}/pakchunk0.pak", $"{Paks}/pakchunk0.ucas", "P/Content/Movies/intro.mp4");
        _mods = new(Path.Combine(Game, Program), Path.Combine(_root, "store"), () => _open, Game, () => _vortex);
    }

    private string Game => Path.Combine(_root, "game");
    private void Write(params string[] paths) { foreach (var p in paths) SafeFile.Write(Path.Combine(Game, p), System.Text.Encoding.UTF8.GetBytes(p)); }

    /// <summary>As Vortex leaves it in the folder where it has put things.</summary>
    private void List(string folder, params (string Path, string Source)[] files) => SafeFile.Write(Path.Combine(Game, folder, "vortex.deployment.json"), new
    {
        instance = "x", version = 1, deploymentMethod = "hardlink_activator",
        files = files.Select(f => new { relPath = f.Path.Replace('/', '\\'), source = f.Source, target = "", time = 1700000000000 }),
    });

    private static ModInfo Known(string id, params string[] files) => new(id, id, "x", "https://example.com", files);
    private static readonly ModInfo Fix = Known("fix", "dsound.dll", "Fix.asi", "Fix.ini");

    private FoundMod Get(string name, params ModInfo[] known) => _mods.Found(known).Single(m => m.Name == name);
    private string[] Files(IEnumerable<string> files) => [.. files.Select(f => Path.GetFileName(f))];
    private string[] All(params ModInfo[] known) => [.. _mods.Found(known).Select(m => $"{(m.Vortex ? "V " : "")}{m.Name} [{m.Place.Replace('\\', '/')}]: {string.Join(" ", Files(m.Files))}")];
    private Dictionary<string, string> Snapshot() => Directory.EnumerateFileSystemEntries(Game, "*", SearchOption.AllDirectories)
        .ToDictionary(e => Path.GetRelativePath(Game, e), e => Directory.Exists(e) ? "" : File.ReadAllText(e));

    [Fact]
    public void Each_mod_comes_with_everything_that_goes_with_it()
    {
        Assert.Empty(All(Fix));
        Write($"{Paks}/~mods/Cool/Cool_P.pak", $"{Paks}/~mods/Cool/Cool_P.ucas", $"{Paks}/~mods/Cool/cool_p.utoc", $"{Paks}/~mods/Cool/readme.txt", $"{Paks}/~mods/Suit_P.pak", $"{Paks}/LogicMods/Logic.pak");
        Write($"{Program}/dsound.dll", $"{Program}/Fix.asi", $"{Program}/Fix.ini", $"{Program}/dwmapi.dll", $"{Program}/ue4ss/UE4SS.dll", $"{Program}/ue4ss/Mods/One/enabled.txt");
        Assert.Equal(["fix []: Fix.asi Fix.ini dsound.dll", "Cool_P [~mods/Cool]: Cool_P.pak Cool_P.ucas cool_p.utoc", "Logic [LogicMods]: Logic.pak", "Suit_P [~mods]: Suit_P.pak", "UE4SS []: dwmapi.dll enabled.txt UE4SS.dll"], All(Fix));
        // Without knowing any, the settings go with their plugin.
        Assert.Equal(["Cool_P", "dsound.dll", "Fix", "Logic", "Suit_P", "UE4SS"], _mods.Found([]).Select(m => m.Name));
        Assert.Equal(["Fix.asi", "Fix.ini"], Files(Get("Fix").Files));
    }

    [Theory]
    [InlineData("P/Content/Movies/fix.mp4", "P/Content/Movies")]
    [InlineData("Engine/fix.bin", "Engine")]
    public void A_recommended_one_can_be_in_any_folder_of_the_game(string file, string place)
    {
        Write(file);
        Assert.Equal([$"fix [{place}]: {Path.GetFileName(file)}"], All(Known("fix", file)));
    }

    [Fact]
    public void What_is_not_a_mod_is_not_told()
    {
        Write($"{Program}/mssmp3.asi", $"{Program}/steam_api64.dll", $"{Program}/P.ini", $"{Paks}/~mods/notes.txt", $"{Paks}/movies/a.pak"); // the sound of an old game, and nothing that loads mods
        Assert.Empty(All());
    }

    [Fact]
    public void What_is_left_of_UE4SS_is_told_too()
    {
        Write($"{Program}/ue4ss/Mods/One/enabled.txt");
        Assert.Equal(["UE4SS [ue4ss/Mods/One]: enabled.txt"], All());
        Directory.Delete(Path.Combine(Game, Program, "ue4ss"), recursive: true);
        Write($"{Program}/dwmapi.dll"); // and without it, this is of anybody
        Assert.Equal(["dwmapi.dll []: dwmapi.dll"], All());
    }

    [Fact]
    public void What_UE4SS_writes_while_it_runs_is_not_another_one()
    {
        foreach (var f in new[] { "dwmapi.dll", "ue4ss/UE4SS.dll" }) SafeFile.Write(Path.Combine(_root, "m", f), "mod"u8.ToArray());
        var mod = _mods.Install("UE4SS", Path.Combine(_root, "m"));
        Write($"{Program}/ue4ss/UE4SS.log");
        Assert.Empty(All());
        Assert.Empty(_mods.Uninstall(mod.Id));
        Assert.Empty(All());
    }

    [Fact]
    public void The_library_that_others_need_stays()
    {
        Write($"{Program}/dsound.dll", $"{Program}/Fix.asi", $"{Program}/Fix.ini", $"{Program}/Other.asi");
        Assert.Equal(["fix []: Fix.asi Fix.ini", "dsound.dll []: dsound.dll", "Other []: Other.asi"], All(Fix));
        _mods.TakeOut(Get("Other", Fix));
        Assert.Equal(["fix []: Fix.asi Fix.ini dsound.dll"], All(Fix));
    }

    [Fact]
    public void Vortex_says_which_files_go_together()
    {
        Write($"{Paks}/~mods/A_P.pak", $"{Paks}/~mods/A_P.utoc", $"{Paks}/~mods/sub/B_P.pak", $"{Paks}/~mods/Mine_P.pak", $"{Program}/Fix.asi", $"{Program}/dsound.dll");
        List($"{Paks}/~mods", ("A_P.pak", "Cool Suit-123-1-0-1700000000"), ("sub/B_P.pak", "Cool Suit-123-1-0-1700000000"), ("gone_P.pak", "Cool Suit-123-1-0-1700000000"));
        List(Program, ("Fix.asi", "Fix-7-2-1700000000"), ("dsound.dll", "Fix-7-2-1700000000"));
        List("", ("P/Content/Movies/intro.mp4", "Cool Suit-123-1-0-1700000000"));
        Assert.Equal(["V Cool Suit [~mods]: A_P.pak A_P.utoc B_P.pak", "V Fix []: dsound.dll Fix.asi", "Mine_P [~mods]: Mine_P.pak"], All());
        var suit = Get("Cool Suit");
        Assert.Equal(("A_P.utoc", 1), (Files(suit.Unsure).Single(), suit.Elsewhere)); // the video is of the game, whatever it says
    }

    [Fact]
    public void A_known_one_can_be_of_Vortex_too()
    {
        Write($"{Program}/dsound.dll", $"{Program}/Fix.asi", $"{Program}/Fix.ini");
        List(Program, ("dsound.dll", "ClairObscurFix-1-1700000000"), ("Fix.asi", "ClairObscurFix-1-1700000000"));
        Assert.Equal(["V fix []: Fix.asi Fix.ini dsound.dll"], All(Fix));
    }

    [Fact]
    public void Vortex_can_have_UE4SS()
    {
        Write($"{Program}/dwmapi.dll", $"{Program}/ue4ss/UE4SS.dll", $"{Program}/ue4ss/UE4SS.log", $"{Program}/ue4ss/Mods/One/main.lua");
        List(Program, ("dwmapi.dll", "UE4SS for P-5-1700000000"), ("ue4ss/UE4SS.dll", "UE4SS for P-5-1700000000"), ("ue4ss/Mods/One/main.lua", "One-6-1700000000"));
        Assert.Equal(["V One [ue4ss/Mods/One]: main.lua", "V UE4SS for P []: dwmapi.dll UE4SS.dll UE4SS.log"], All());
    }

    [Theory]
    [InlineData("{ broken")] [InlineData("null")] [InlineData("[]")] [InlineData("{}")] [InlineData("huge")] [InlineData("in use")]
    public void If_its_list_cannot_be_read_everything_there_is_of_Vortex(string list)
    {
        Write($"{Paks}/~mods/A_P.pak", $"{Paks}/LogicMods/B.pak");
        var path = Path.Combine(Game, Paks, "~mods", "vortex.deployment.json");
        File.WriteAllText(path, list);
        if (list == "huge") using (var file = File.OpenWrite(path)) file.SetLength(9_000_000);
        using var lockd = list == "in use" ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None) : null;
        Assert.Equal(["V A_P [~mods]: A_P.pak", "B [LogicMods]: B.pak"], All());
    }

    [Theory]
    [InlineData("""{ "files": [] }""")]
    [InlineData("""{ "files": [null, {}, { "relPath": "A_P.pak" }, { "source": "x" }, { "relPath": "A_P.pak", "source": "" }, { "relPath": "", "source": "x" }] }""")]
    public void An_entry_that_says_nothing_is_nothing(string list)
    {
        Write($"{Paks}/~mods/A_P.pak");
        File.WriteAllText(Path.Combine(Game, Paks, "~mods", "vortex.deployment.json"), list);
        Assert.Equal(["A_P [~mods]: A_P.pak"], All());
    }

    [Fact]
    public void A_list_that_lies_cannot_take_out_anything_of_the_game()
    {
        Write($"{Paks}/~mods/A_P.pak");
        File.WriteAllText(Path.Combine(_root, "outside.txt"), "x");
        var inside = new[] { "A_P.pak", "../pakchunk0.pak", "..\\pakchunk0.ucas", "../../../Binaries/Win64/P.exe" };
        List($"{Paks}/~mods", [.. inside.Concat(["../../../../../outside.txt", Path.Combine(_root, "outside.txt"), "/etc/hostname", "C:/Windows/win.ini", "no\0name"]).Select(f => (f, "Evil-1-1700000000"))]);
        var evil = Assert.Single(_mods.Found([]));
        Assert.Equal(("A_P.pak", 3), (Files(evil.Files).Single(), evil.Elsewhere));
        var before = Snapshot();
        _mods.TakeOut(evil);
        Assert.Equal(before.Where(f => !f.Key.EndsWith("A_P.pak")), Snapshot());
    }

    [Theory]
    [InlineData("a\0.pak")]
    [InlineData("long")] // Windows does not take more than 32,767
    public void A_path_that_is_none_does_not_hide_the_rest(string path)
    {
        Write($"{Paks}/~mods/A_P.pak");
        List($"{Paks}/~mods", ("A_P.pak", "Cool-1-1700000000"), (path == "long" ? new('a', 40_000) : path, "Cool-1-1700000000"));
        Assert.Equal(["V Cool [~mods]: A_P.pak"], All());
    }

    [Theory]
    [InlineData("{}")] // it would be all of Vortex
    [InlineData("""{ "files": [{ "relPath": "A_P.pak", "source": "Official patch" }, { "relPath": "B_P.pak", "source": "Official patch" }] }""")]
    public void A_download_does_not_speak_for_Vortex(string list)
    {
        Write($"{Paks}/~mods/A_P.pak", $"{Paks}/~mods/B_P.pak");
        var zip = Path.Combine(_root, "x.zip");
        using (var a = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
            foreach (var (name, text) in new[] { ("~mods/New_P.pak", "x"), ("~mods/vortex.deployment.json", list), ("~mods/VORTEX.Deployment.x.JSON", list), ("~mods/Sub/vortex.deployment.x.json", list), ("~mods/__FOLDER_managed_by_vortex", "") })
                using (var to = new StreamWriter(a.CreateEntry(name).Open())) to.Write(text);
        ModArchive.Extract(zip, Path.Combine(_root, "unpack"));
        _mods.Install("New", Path.Combine(_root, "unpack"));
        Assert.Equal(["A_P [~mods]: A_P.pak", "B_P [~mods]: B_P.pak"], All());
        Assert.DoesNotContain(Directory.GetFiles(_root, "*", SearchOption.AllDirectories), f => f.Contains("vortex", StringComparison.OrdinalIgnoreCase) && !f.Contains("unpack")); // Windows does not tell capitals apart
    }

    [Theory] // the program is in P/Binaries/Win64
    [InlineData("Content/x.bin", "P/Content")]
    [InlineData("Content/Movies/x.mp4", "P/Content/Movies")]
    [InlineData("Engine/x.bin", "Engine")]
    [InlineData("x.bin", "")]
    public void A_recommended_one_can_be_anywhere_in_the_game(string file, string place)
    {
        Write(Path.Combine(place.Length > 0 ? place : Program, Path.GetFileName(file)));
        Assert.Equal([$"any [{place}]: {Path.GetFileName(file)}"], All(Known("any", file)));
    }

    [Fact]
    public void Nothing_takes_the_place_of_what_Vortex_has_put()
    {
        Write($"{Paks}/~mods/A_P.pak", $"{Program}/version.dll");
        List($"{Paks}/~mods", ("A_P.pak", "Cool-1-1700000000"));
        string Ask(string file)
        {
            var archive = Path.Combine(_root, $"{Guid.NewGuid():N}.zip");
            using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create)) zip.CreateEntry(file);
            return string.Join(" ", _mods.Ask(GameProfile.Generic("G", "P.exe", 1), new(false, ""), archive, null));
        }
        _vortex = true;
        Assert.Equal("Ocuparía el sitio de «Cool», que ha puesto Vortex. Para quitarlo, abre Vortex, desactívalo y pulsa «Deploy Mods».", Assert.Throws<ModException>(() => Ask("A_P.pak")).Message);
        Assert.Contains("que pusiste a mano (version.dll)", Ask("version.dll"));
        _vortex = false; // it was uninstalled and left everything there
        Assert.Contains("Ocupará el sitio de otro mod", Ask("A_P.pak"));
    }

    [Fact]
    public void Its_marks_say_which_folders_are_of_Vortex()
    {
        foreach (var mark in new[] { "__folder_managed_by_vortex", ".__folder_managed_by_vortex", "__delete_if_empty" }) Write($"{Paks}/~mods/{mark[..4].Trim('.')}{mark.Length}/A_P.pak", $"{Paks}/~mods/{mark[..4].Trim('.')}{mark.Length}/{mark}");
        Write($"{Paks}/~mods/__folder_managed_by_vortex", $"{Paks}/~mods/Mine_P.pak", $"{Program}/ue4ss/__folder_managed_by_vortex", $"{Program}/ue4ss/UE4SS.dll");
        // It was the first to need ~mods, and that says nothing of what is in there. Nobody else puts things in ue4ss.
        Assert.Equal(["A_P: True A_P.pak", "A_P: True A_P.pak", "A_P: True A_P.pak", "Mine_P: False Mine_P.pak", "UE4SS: True UE4SS.dll"], _mods.Found([]).Select(m => $"{m.Name}: {m.Vortex} {string.Join(" ", Files(m.Files))}"));
    }

    [Theory]
    [InlineData("Cool Suit-1234-1-2-1700000000", "Cool Suit")]
    [InlineData("Cool-Suit v2-1234-v1-2b-0-1700000000", "Cool-Suit v2")]
    [InlineData("Cool Suit-1234-1-2-1700000000.1", "Cool Suit.1")] // the second time that it was installed
    [InlineData("ClairObscurFix_0.0.9", "ClairObscurFix_0.0.9")]
    [InlineData("Version 2-1", "Version 2-1")]
    [InlineData("-1234-1700000000", "-1234-1700000000")]
    [InlineData("Cool\nSuit\u202E!-1234-1700000000", "Cool Suit !")] // whoever wrote the list could make it look like something that we say
    public void Names_come_without_the_numbers_of_the_download(string source, string name) => Assert.Equal(name, DownloadFinder.NameOf(source));

    [Fact]
    public void However_long_a_name_is_it_is_read_at_once_and_told_short()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var numbers = string.Concat(Enumerable.Repeat("-1", 10_000));
        Assert.Equal((100, 100), (DownloadFinder.NameOf(numbers + "x").Length, DownloadFinder.NameOf(numbers + "-1700000000").Length));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"{clock.Elapsed}");
    }

    [Fact]
    public void Names_do_not_push_the_question_out_of_the_screen_or_turn_it_around()
    {
        var stem = $"sk\u202Ein{new string('a', 150)}_P"; // what comes after that one is read backwards
        foreach (var extension in new[] { "pak", "ucas", "utoc", "a", "b", "c", "d", "e" }) Write($"{Paks}/~mods/su\u202Eit/{stem}.{extension}");
        var mod = Assert.Single(_mods.Found([]));
        Assert.DoesNotContain('\u202E', $"{mod.Name} {mod.Place} {_mods.AskOut(mod)}");
        List($"{Paks}/~mods", ($"su\u202Eit/{stem}.pak", "Cool-1-1700000000")); // and the others may be of another
        var ask = _mods.AskOut(Get("Cool"));
        Assert.Contains("_P.a, ", ask);
        Assert.True(ask.Length < 1_200, $"{ask.Length}");
    }

    [Fact]
    public void Nothing_of_what_is_taken_out_is_lost()
    {
        Write($"{Program}/ue4ss/UE4SS.dll", $"{Program}/ue4ss/Mods/One/notes.sorakami"); // as the files that are half written
        var before = Snapshot();
        _mods.TakeOut(Get("UE4SS"));
        _mods.GiveBack(_mods.Away().Single().Id);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void One_that_is_taken_out_can_come_back()
    {
        Write($"{Paks}/~mods/Cool/Cool_P.pak", $"{Paks}/~mods/Cool/Cool_P.ucas", $"{Program}/dsound.dll", $"{Program}/Fix.asi", $"{Program}/Fix.ini");
        var before = Snapshot();
        _mods.TakeOut(Get("Cool_P", Fix));
        Assert.False(Directory.Exists(Path.Combine(Game, Paks, "~mods")));
        _mods.TakeOut(Get("fix", Fix));
        Assert.Equal(["P.exe"], Directory.GetFiles(Path.Combine(Game, Program)).Select(f => Path.GetFileName(f)));
        Assert.Empty(_mods.Found([Fix]));
        Assert.Equal((0, 0), (_mods.Installed().Count, _mods.Damaged)); // they are not of this app
        Assert.Equal([("fix", "fix"), ("Cool_P", null)], _mods.Away().Select(m => (m.Name, m.ModId)));
        foreach (var away in _mods.Away()) _mods.GiveBack(away.Id);
        Assert.Equal(before, Snapshot());
        Assert.Contains("ya no está guardado", Assert.Throws<ModException>(() => _mods.GiveBack("x")).Message);
    }

    [Fact]
    public void Says_what_it_is_going_to_do()
    {
        Write([.. Enumerable.Range(1, 9).Select(i => $"{Paks}/~mods/A{i}_P.pak"), $"{Paks}/~mods/A1_P.utoc", $"{Program}/version.dll"]);
        List($"{Paks}/~mods", [.. Enumerable.Range(1, 9).Select(i => ($"A{i}_P.pak", "Many-1-1700000000")), ("../../Movies/intro.mp4", "Many-1-1700000000")]);
        var ask = _mods.AskOut(Get("Many"));
        Assert.Contains("Sacaré del juego A1_P.pak, A1_P.utoc, A2_P.pak, A3_P.pak, A4_P.pak y 5 más. Lo guardo", ask);
        Assert.Contains("Puede ser de otro mod: A1_P.utoc.", ask);
        Assert.Contains("ficheros en otras carpetas del juego (1), y esos no los toco", ask);
        Assert.DoesNotContain("deja de abrirse", ask);
        ask = _mods.AskOut(Get("version.dll"));
        Assert.Contains("Sacaré del juego version.dll. Lo guardo", ask);
        Assert.Contains("Si el juego deja de abrirse, devuélvelo.", ask);
        Assert.DoesNotContain("otro mod", ask);
    }

    [Fact]
    public void Refuses_when_it_is_not_the_moment()
    {
        Write($"{Paks}/~mods/A_P.pak", $"{Program}/version.dll");
        List($"{Paks}/~mods", ("A_P.pak", "Cool-1-1700000000"));
        var (theirs, mine) = (Get("Cool"), Get("version.dll"));
        _vortex = true;
        Assert.Contains("abre Vortex, desactívalo y pulsa «Deploy Mods»", Assert.Throws<ModException>(() => _mods.TakeOut(theirs)).Message);
        _mods.TakeOut(mine);
        _vortex = false; // it was uninstalled and left everything there
        _open = true;
        Assert.Contains("Cierra el juego primero", Assert.Throws<ModException>(() => _mods.TakeOut(theirs)).Message);
        Assert.Contains("Cierra el juego primero", Assert.Throws<ModException>(() => _mods.GiveBack(_mods.Away().Single().Id)).Message);
        _open = false;
        File.Delete(theirs.Files[0]);
        Assert.Contains("Ha cambiado", Assert.Throws<ModException>(() => _mods.TakeOut(theirs)).Message);
        Write($"{Paks}/~mods/A_P.pak");
        _mods.TakeOut(theirs);
        Assert.Equal(["Cool", "version.dll"], _mods.Away().Select(m => m.Name));
    }

    [Fact]
    public void Does_not_come_back_over_one_installed_from_here()
    {
        Write($"{Program}/dsound.dll", $"{Program}/Fix.asi", $"{Program}/Fix.ini");
        _mods.TakeOut(Get("fix", Fix));
        foreach (var f in Fix.Files) SafeFile.Write(Path.Combine(_root, "m", f), "new"u8.ToArray());
        var mod = _mods.Install("The new one", Path.Combine(_root, "m"), modId: "fix");
        Assert.Contains("En su sitio está «The new one»", Assert.Throws<ModException>(() => _mods.GiveBack(_mods.Away().Single().Id)).Message);
        _mods.Uninstall(mod.Id);
        _mods.GiveBack(_mods.Away().Single().Id);
        Assert.Equal(["fix []: Fix.asi Fix.ini dsound.dll"], All(Fix));
    }

    [Fact]
    public void Steam_can_write_the_folder_of_the_game_in_another_way()
    {
        Write($"{Paks}/~mods/A_P.pak");
        foreach (var root in new[] { null, Game + Path.DirectorySeparatorChar, Path.Combine(_root, "somewhere else"), Path.Combine(Game, Program), OperatingSystem.IsWindows() ? Game.ToUpperInvariant() : Game })
        {
            var mods = new ModInstaller(Path.Combine(Game, Program) + Path.DirectorySeparatorChar, Path.Combine(_root, "store"), root: root);
            if (root == Path.Combine(Game, Program)) { Assert.Empty(mods.Found([])); continue; } // it says that the rest is not of the game
            mods.TakeOut(Assert.Single(mods.Found([])));
            Assert.Empty(mods.Found([]));
            mods.GiveBack(mods.Away().Single().Id);
            Assert.Single(mods.Found([]));
        }
    }
}
