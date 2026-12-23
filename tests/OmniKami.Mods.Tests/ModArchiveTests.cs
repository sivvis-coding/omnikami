using System.IO.Compression;
using OmniKami.Games;
using OmniKami.Mods;

namespace OmniKami.Mods.Tests;

public class ModArchiveTests
{
    private readonly string _root = Directory.CreateTempSubdirectory("ok").FullName;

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

    [Fact]
    public void Unpacks_a_7z()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "small.7z");
        Assert.Equal(["sub/OptiScaler.dll", "readme.txt"], ModArchive.List(path).OrderDescending());
        ModArchive.Extract(path, Out);
        Assert.Equal("library", File.ReadAllText(Path.Combine(Out, "sub", "OptiScaler.dll")).Trim());
    }

    [Theory]
    [InlineData("../evil.dll")]
    [InlineData("a/../../evil.dll")]
    [InlineData("..\\evil.dll")]
    [InlineData("C:\\evil.dll")]
    public void Never_writes_outside(string name)
    {
        Assert.Contains("fuera de su carpeta", Assert.Throws<ModException>(() => ModArchive.Extract(Zip("a.zip", (name, "x")), Out)).Message);
        Assert.False(File.Exists(Path.Combine(_root, "evil.dll")));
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
}
