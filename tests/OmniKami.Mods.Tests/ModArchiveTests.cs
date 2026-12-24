using System.IO.Compression;
using OmniKami.Games;
using OmniKami.Mods;

namespace OmniKami.Mods.Tests;

public class ModArchiveTests : InFolder
{
    private string Zip(string name, params (string Name, string Text)[] files)
    {
        var path = Path.Combine(_root, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (n, text) in files)
        {
            using var w = new StreamWriter(zip.CreateEntry(n).Open());
            w.Write(text);
        }
        return path;
    }
    private string Out => Path.Combine(_root, "out");
    private static ModInfo Mod(params string[] files) => new("m", "M", "x", "https://example.com", files);

    [Fact]
    public void Unpacks_a_zip()
    {
        ModArchive.Extract(Zip("a.zip", ("x/a.dll", "one"), ("b.ini", "two")), Out);
        Assert.Equal("one", File.ReadAllText(Path.Combine(Out, "x", "a.dll")));
    }

    [Theory]
    [InlineData("damaged-null.7z")]
    [InlineData("damaged-overflow.7z")]
    [InlineData("damaged-inside.7z")]
    [InlineData("huge-sizes.zip")]
    public void A_hostile_archive_is_refused_without_drama(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", name);
        Assert.Throws<ModException>(() => ModArchive.Extract(path, Out));
        var downloads = Directory.CreateDirectory(Path.Combine(_root, "downloads")).FullName;
        File.Copy(path, Path.Combine(downloads, name));
        Assert.Null(DownloadFinder.Find(downloads, Mod("other.dll"))); // looking at it does not fail either
    }

    [Fact]
    public void Too_many_files_are_refused_even_to_list()
    {
        var path = Path.Combine(_root, "many.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            for (int i = 0; i <= 20_000; i++) zip.CreateEntry($"{i}");
        Assert.Contains("demasiado grande", Assert.Throws<ModException>(() => ModArchive.List(path)).Message);
    }

    [Fact]
    public void Unpacks_a_7z()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "small.7z");
        Assert.Equal(["sub/OptiScaler.dll"], ModArchive.List(path)); // and a readme.txt, that is not for the game
        ModArchive.Extract(path, Out);
        Assert.Equal("library", File.ReadAllText(Path.Combine(Out, "sub", "OptiScaler.dll")).Trim());
        Assert.Single(Directory.GetFileSystemEntries(Out));
    }

    [Theory]
    [InlineData("../evil.dll")]
    [InlineData("a/../../evil.dll")]
    [InlineData("..\\evil.dll")]
    public void Never_writes_outside(string name)
    {
        Assert.Contains("fuera de su carpeta", Assert.Throws<ModException>(() => ModArchive.Extract(Zip("a.zip", (name, "x")), Out)).Message);
        Assert.False(File.Exists(Path.Combine(_root, "evil.dll")));
    }

    [Theory]
    [InlineData("bad\0.dll")]
    [InlineData("dinput8.dll.")]
    [InlineData("dinput8.dll ")]
    [InlineData("setup.exe::$DATA")]
    [InlineData("C:\\evil.dll")]
    public void A_name_that_Windows_would_change_is_refused(string name) =>
        Assert.Contains("nombre no permitido", Assert.Throws<ModException>(() => ModArchive.List(Zip("a.zip", (name, "x")))).Message);

    [Theory]
    [InlineData("skin\u202Egpj.dll")] // reads as "skinlld.jpg"
    [InlineData("skin\u2066.dll")]
    [InlineData("skin.dll\u2028Es seguro")]
    public void A_name_that_reads_as_something_else_is_refused_without_repeating_it(string name)
    {
        var said = Assert.Throws<ModException>(() => ModArchive.List(Zip("a.zip", (name, "x")))).Message;
        Assert.Contains("nombre no permitido (skin", said);
        Assert.DoesNotContain(said, c => c is >= '\u2028' and <= '\u202E' or >= '\u2066' and <= '\u2069');
    }

    [Theory]
    [InlineData("data", "Data/x.dll")]
    [InlineData("a/b/x.dll", "a/b")]
    public void A_file_that_is_also_a_folder_is_refused_before_copying_anything(string one, string other)
    {
        var path = Zip("a.zip", ("fix.ini", ""), (one, "x"), (other, "x"));
        Assert.Contains("a la vez", Assert.Throws<ModException>(() => ModArchive.List(path)).Message);
        Assert.Contains("a la vez", Assert.Throws<ModException>(() => ModArchive.Extract(path, Out)).Message);
        Assert.Empty(Directory.GetFileSystemEntries(Out));
    }

    [Fact]
    public void Names_that_no_game_could_open_are_refused_before_going_through_their_folders()
    {
        var path = Zip("a.zip", [.. Enumerable.Range(0, 5).Select(i => ($"{i}/" + string.Concat(Enumerable.Repeat("a/", 30_000)) + "x_P.pak", "x"))]);
        Assert.Contains("demasiado largo", Assert.Throws<ModException>(() => ModArchive.List(path)).Message);
        Assert.Single(ModArchive.List(Zip("b.zip", (new string('a', 200) + "/x.dll", "x"))));
        string Deep(int folders) => string.Concat(Enumerable.Repeat("a/", folders)) + "x.dll";
        Assert.Contains("demasiado largo", Assert.Throws<ModException>(() => ModArchive.List(Zip("c.zip", (Deep(51), "x")))).Message);
        Assert.Single(ModArchive.List(Zip("d.zip", (Deep(50), "x"))));
    }

    [Fact]
    public void A_damaged_download_is_explained()
    {
        var good = Zip("a.zip", ("a.dll", new string('x', 5000)));
        var cut = Path.Combine(_root, "cut.zip");
        File.WriteAllBytes(cut, File.ReadAllBytes(good)[..40]);
        File.WriteAllText(Path.Combine(_root, "page.zip"), "<html>Please log in</html>");
        Assert.Contains("dañado", Assert.Throws<ModException>(() => ModArchive.Extract(cut, Out)).Message);
        Assert.Contains("dañado", Assert.Throws<ModException>(() => ModArchive.Extract(Path.Combine(_root, "page.zip"), Out)).Message);
    }

    [Fact]
    public void Finds_the_newest_download_of_a_mod_by_what_is_inside()
    {
        File.SetLastWriteTimeUtc(Zip("old.zip", ("dinput8.dll", ""), ("smooth.ini", "")), DateTime.UtcNow.AddDays(-2));
        var newest = Zip("whatever (1).zip", ("folder/dinput8.dll", ""), ("folder/smooth.ini", ""));
        Zip("other.zip", ("dinput8.dll", ""), ("other.ini", ""));
        File.WriteAllText(Path.Combine(_root, "half.zip"), "PK");
        Assert.Equal(newest, DownloadFinder.Find(_root, Mod("dinput8.dll", "smooth.ini")));
        Assert.Null(DownloadFinder.Find(_root, Mod("nope.dll")));
    }

    [Fact]
    public void Recognises_a_download_whose_files_are_renamed_later()
    {
        var mod = Mod("dxgi.dll") with { Rename = new Dictionary<string, string> { ["OptiScaler.dll"] = "dxgi.dll" } };
        Assert.True(DownloadFinder.Matches(["OptiScaler.dll"], mod));
        Assert.False(DownloadFinder.Matches(["dxgi.dll"], mod));
    }

    [Theory]
    [InlineData("EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe", "Easy Anti-Cheat")]
    [InlineData("bin/BattlEye/BEService.exe", "BattlEye")]
    [InlineData("bin/game.exe", null)]
    public void Notices_anti_cheat(string file, string? expected)
    {
        var path = Path.Combine(_root, "game", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        Assert.Equal(expected, AntiCheatScan.Find(Path.Combine(_root, "game")));
    }

    [Theory]
    [InlineData(1 << 27, true)] // what some big ones are compressed with
    [InlineData(int.MaxValue, false)]
    public void Opens_what_is_very_compressed_but_not_at_any_price(int memory, bool opens)
    {
        var path = Path.Combine(_root, "big.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var w = zip.CreateEntry("a.pak", CompressionLevel.NoCompression).Open())
            w.Write([9, 20, 5, 0, 0x5D, .. BitConverter.GetBytes(memory), 0, 54, 155, 200, 187, 72, 51, 255, 255, 247, 60, 64, 0]);
        var bytes = File.ReadAllBytes(path);
        int Header(byte kind, byte version) => bytes.AsSpan().IndexOf([(byte)'P', (byte)'K', kind, version]);
        // Written as it comes, and then said to be LZMA, of three bytes.
        (bytes[Header(3, 4) + 8], bytes[Header(1, 2) + 10], bytes[Header(3, 4) + 22], bytes[Header(1, 2) + 24]) = (14, 14, 3, 3);
        File.WriteAllBytes(path, bytes);
        void Extract() => ModArchive.Extract(path, Path.Combine(_root, "out"));
        if (!opens) { Assert.Contains("demasiada memoria", Assert.Throws<ModException>(Extract).Message); return; }
        Extract();
        Assert.Equal("mod", File.ReadAllText(Path.Combine(_root, "out", "a.pak")));
    }
}
