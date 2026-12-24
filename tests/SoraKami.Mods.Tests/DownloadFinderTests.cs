using System.IO.Compression;
using SoraKami.Games;
using SoraKami.Mods;

namespace SoraKami.Mods.Tests;

public class DownloadFinderTests : InFolder
{
    private string Downloads => Directory.CreateDirectory(Path.Combine(_root, "downloads")).FullName;

    private string Zip(string name, params string[] files)
    {
        var path = Path.Combine(Downloads, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var file in files) zip.CreateEntry(file);
        return path;
    }

    private static ModInfo Mod(params string[] files) => new("m", "M", "x", "https://example.com", files);
    private static readonly ModInfo Fix = Mod("dinput8.dll", "MineFix.asi") with { Id = "minefix", Name = "MineFix" };
    private static readonly ModInfo Theirs = Mod("dsound.dll", "TheirFix.asi") with { Id = "theirfix", Name = "TheirFix" };
    private static readonly ModInfo Everywhere = Mod("dxgi.dll", "Scaler.ini") with { Id = "scaler", Name = "Scaler", Rename = new Dictionary<string, string> { ["Scaler.dll"] = "dxgi.dll" } };
    private static GameProfile Game(string id, string name, params ModInfo[] mods) => GameProfile.Generic(name, "", null) with { Id = id, Mods = mods };
    private static readonly GameProfile Mine = Game("mine", "Mine", Fix), Other = Game("other", "The Other", Theirs, Everywhere), Another = Game("another", "Another", Everywhere);

    /// <summary>A game with these files in it.</summary>
    private string Folder(params string[] files)
    {
        var folder = Path.Combine(_root, "game");
        foreach (var file in files.Append("readme.txt"))
        {
            var path = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }
        return folder;
    }

    private const string Unreal = "Proj/Content/Paks/pakchunk0.pak", NotUnreal = "Trae ficheros del motor Unreal, y este juego no lo usa.";

    [Theory]
    [InlineData("data/a.bin", "Cool_P.pak,Cool_P.ucas,Cool_P.utoc", NotUnreal)]
    [InlineData("data/a.pak", "Cool_P.UTOC", NotUnreal)]
    [InlineData("data/a.pak", "SB/Content/Paks/~mods/Cool_P.pak", NotUnreal)]
    [InlineData("data/a.pak", "Cool.pak", null)] // others use them too
    [InlineData("data/a.bin", "Cool.pak", "Trae ficheros .pak, y este juego no tiene ninguno.")]
    [InlineData("data/a.bin", "Cool/Cool.dll,Cool/readme.txt", null)]
    [InlineData(Unreal, "Cool_P.pak,Cool_P.ucas,Cool_P.utoc", null)]
    [InlineData(Unreal, "~mods/Cool_P.pak", null)]
    [InlineData(Unreal, "SB/Content/Paks/~mods/Cool_P.pak", "Va en la carpeta «SB», y la de este juego es «Proj».")]
    [InlineData(Unreal, "Cool/SB/Binaries/Win64/ue4ss/a.lua", "Va en la carpeta «SB», y la de este juego es «Proj».")]
    [InlineData(Unreal, "Cool 1.2/proj/content/paks/~mods/Cool_P.pak", null)]
    [InlineData(Unreal, "Proj/Plugins/Cool/Content/Paks/Cool.pak,Proj/a.txt", null)]
    [InlineData(Unreal, "Proj/Plugins/Cool/Plugins/Inner/Content/Paks/Cool.pak", null)]
    [InlineData(Unreal, "Other/Binaries/Data/x.bin", null)]
    [InlineData(Unreal, "Engine/Binaries/Win64/a.dll", null)] // every one of them has it
    public void What_is_inside_may_be_for_another_game(string game, string archive, string? why)
    {
        var path = Zip("cool.zip", archive.Split(','));
        Assert.Equal([(path, null, why)], DownloadFinder.Others(Downloads, Mine, [Mine, Other], Folder(game), Folder()).Select(o => (o.Path, o.Mod, o.NotFor)));
    }

    [Theory]
    [InlineData("Proj/Binaries/Win64")]
    [InlineData("")]
    public void The_folder_of_the_program_is_enough_to_know_that_it_uses_Unreal(string program)
    {
        var folder = Path.Combine(Folder(Unreal, "Proj/Binaries/Win64/game.exe"), program);
        Zip("cool.zip", "Cool_P.ucas");
        Zip("theirs.zip", "SB/Content/Paks/a.pak");
        Assert.Equal([("cool.zip", false), ("theirs.zip", true)],
            DownloadFinder.Others(Downloads, Mine, [Mine], folder, null).Select(o => (Path.GetFileName(o.Path), o.NotFor is not null)).Order());
    }

    [Fact]
    public void What_is_not_known_of_the_game_is_no_reason()
    {
        Zip("pak.zip", "Cool.pak");
        Assert.Null(DownloadFinder.Others(Downloads, Mine, [Mine], Folder("a.bin"), null).Single().NotFor); // they may be in another folder
        Zip("unreal.zip", "Cool.ucas");
        Assert.All(DownloadFinder.Others(Downloads, Mine, [Mine], null, null), o => Assert.Null(o.NotFor));
        Assert.All(DownloadFinder.Others(Downloads, Mine, [Mine], Path.Combine(_root, "gone"), Path.Combine(_root, "gone")), o => Assert.Null(o.NotFor));
    }

    [Fact]
    public void The_mods_of_other_games_are_known_by_their_files()
    {
        Zip("theirs.zip", "dsound.dll", "TheirFix.asi");
        Zip("everywhere.zip", "Scaler.dll", "Scaler.ini");
        Zip("door.zip", "dsound.dll");
        var others = DownloadFinder.Others(Downloads, Mine, [Mine, Other, Another], null, null).ToDictionary(o => Path.GetFileName(o.Path), o => o.NotFor);
        Assert.Equal("Es TheirFix, para The Other.", others["theirs.zip"]);
        Assert.Null(others["everywhere.zip"]); // it is for more than one, so it may be for this one too
        Assert.Null(others["door.zip"]);
    }

    [Fact]
    public void The_recommended_ones_are_not_among_the_others_but_their_older_downloads_are()
    {
        File.SetLastWriteTimeUtc(Zip("old.zip", "dinput8.dll", "MineFix.asi", "GamePass/dinput8.dll"), DateTime.UtcNow.AddDays(-2)); // of these, always the main version
        var newest = Zip("new.zip", "dinput8.dll", "MineFix.asi");
        Assert.Equal([newest], DownloadFinder.Find(Downloads, Mine.Mods));
        var old = DownloadFinder.Others(Downloads, Mine, [Mine], null, null).Single();
        Assert.Equal(("old.zip", Fix, null, null), (Path.GetFileName(old.Path), old.Mod, old.NotFor, old.Choice));
    }

    [Fact]
    public void One_with_several_versions_is_there_once_for_each_if_the_game_uses_Unreal()
    {
        var path = Zip("suit.zip", "Black/Suit_P.pak", "Red/Suit_P.pak");
        var game = Folder(Unreal, "Proj/Binaries/Win64/game.exe");
        Assert.Equal([(path, "Black", null), (path, "Red", null)],
            DownloadFinder.Others(Downloads, Mine, [Mine], Path.Combine(game, "Proj/Binaries/Win64"), game).Select(o => (o.Path, o.Choice, o.NotFor)));
        Assert.Null(DownloadFinder.Others(Downloads, Mine, [Mine], null, game).Single().Choice); // nobody knows yet where it would go
    }

    [Fact]
    public void Papers_are_not_offered()
    {
        Zip("invoices.zip", "january.pdf", "february.pdf");
        Assert.Empty(DownloadFinder.Others(Downloads, Mine, [Mine], null, null));
    }

    [Fact]
    public void One_that_cannot_be_read_is_there_too()
    {
        File.WriteAllText(Path.Combine(Downloads, "half.zip"), "PK");
        Assert.Equal((null, null), DownloadFinder.Others(Downloads, Mine, [Mine, Other], Folder("a.bin"), Folder()).Select(o => (o.Mod, o.NotFor)).Single());
    }

    [Theory] // what many mods come with does not say which one it is
    [InlineData("dinput8.dll", "dinput8.dll", false)]
    [InlineData("dinput8.dll,smooth.ini", "dinput8.dll,other.ini", false)]
    [InlineData("dinput8.dll,smooth.ini", "x/DINPUT8.dll,x/smooth.ini", true)]
    [InlineData("smooth.asi", "dinput8.dll,smooth.asi", true)]
    public void Only_a_file_of_its_own_says_which_one_it_is(string mod, string archive, bool same) =>
        Assert.Equal(same, DownloadFinder.Matches(archive.Split(','), Mod(mod.Split(','))));
}
