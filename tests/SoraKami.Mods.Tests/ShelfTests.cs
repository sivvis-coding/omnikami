using SoraKami.Games;
using SoraKami.Mods;

namespace SoraKami.Mods.Tests;

public class ShelfTests : InFolder
{
    private static readonly string[] Files = ["Paks/~mods/Cool/Cool.pak", "Paks/~mods/Cool/Cool.ucas", "bin/dxgi.dll"];
    private string Game => Path.Combine(_root, "game");
    private string Store => Path.Combine(_root, "store");
    /// <summary>What happens each time that something is about to be moved.</summary>
    private Action _moving = () => { };
    private bool _otherDisk;

    public ShelfTests()
    {
        foreach (var f in Files.Append("Paks/game.pak")) Write(f, $"what is in {f}");
        File.SetAttributes(Path.Combine(Game, Files[1]), FileAttributes.ReadOnly);
    }

    private void Write(string path, string text) => SafeFile.Write(Path.Combine(Game, path), System.Text.Encoding.UTF8.GetBytes(text));

    private Shelf Open(string? game = null, bool ofSteam = false) => new(Store, game ?? Game, ofSteam) { SameDisk = (_, _) => { _moving(); return !_otherDisk; } };
    private void Take(Shelf? shelf = null) => (shelf ?? Open()).Take("Cool", "cool", Files);
    private void GiveBack(Shelf? shelf = null) { shelf ??= Open(); shelf.GiveBack(shelf.All().Single(), _ => null); }

    /// <summary>Everything there is in the game, with its folders.</summary>
    private Dictionary<string, string> Snapshot(string? game = null) => Directory.EnumerateFileSystemEntries(game ?? Game, "*", SearchOption.AllDirectories)
        .ToDictionary(e => Path.GetRelativePath(game ?? Game, e), e => Directory.Exists(e) ? "" : $"{File.ReadAllText(e)} {File.GetLastWriteTimeUtc(e):O} {File.GetAttributes(e).HasFlag(FileAttributes.ReadOnly)}");

    [Theory, InlineData(false), InlineData(true)]
    public void A_mod_goes_away_and_comes_back_as_it_was(bool otherDisk)
    {
        _otherDisk = otherDisk;
        var before = Snapshot();
        Take();
        Assert.Equal([Path.Combine("Paks", "game.pak"), "Paks"], Snapshot().Keys.OrderByDescending(k => k.Length));
        var away = Assert.Single(Open().All());
        Assert.Equal(("Cool", "cool", true), (away.Name, away.ModId, away.Complete));
        Assert.Equal(Files.Select(f => f.Replace('/', Path.DirectorySeparatorChar)).Order(StringComparer.Ordinal), away.Files);
        GiveBack();
        Assert.Equal(before, Snapshot());
        Assert.Empty(Directory.GetFileSystemEntries(Store));
    }

    [Fact]
    public void Two_at_the_same_moment_do_not_share_a_folder()
    {
        for (int i = 0; i < 200; i++) Assert.False(Directory.CreateDirectory(Path.Combine(Store, Shelf.NewId(Store))).EnumerateFiles().Any());
        Assert.Equal(200, Directory.GetDirectories(Store).Length);
    }

    [Fact]
    public void It_really_works_between_disks() // the machine that checks every change has the temporary files in C: and the code in D:
    {
        var store = Path.Combine(AppContext.BaseDirectory, Path.GetRandomFileName());
        var before = Snapshot();
        Shelf shelf = new(store, Game, ofSteam: false);
        Take(shelf);
        Assert.Equal(2, Snapshot().Count);
        GiveBack(shelf);
        Assert.Equal(before, Snapshot());
        Directory.Delete(store);
    }

    [Theory, InlineData(false, false), InlineData(false, true), InlineData(true, false), InlineData(true, true)]
    public void The_machine_can_die_at_any_moment(bool otherDisk, bool givingBack)
    {
        _otherDisk = otherDisk;
        var before = Snapshot();
        for (int when = 1; when <= Files.Length; when++)
        {
            if (givingBack) Take();
            Fails(when, new InvalidOperationException("dead"));
            Assert.Throws<InvalidOperationException>(() => { if (givingBack) GiveBack(); else Take(); });
            _moving = () => { };
            // Before the first one was moved there is nothing to give back.
            Assert.Equal(when > 1 || givingBack ? 1 : 0, Open().All().Count);
            Assert.All(Open().All(), m => Assert.False(m.Complete));
            foreach (var away in Open().All()) Open().GiveBack(away, _ => null);
            Assert.Equal(before, Snapshot());
        }
    }

    /// <summary>From that file on, or only that one.</summary>
    private void Fails(int file, Exception how, bool always = false)
    {
        int moves = -1; // the first question is only to know if there is room
        _moving = () => { if (++moves == file || always && moves > file) throw how; };
    }

    [Theory, InlineData(false, false), InlineData(false, true), InlineData(true, false), InlineData(true, true)]
    public void If_one_cannot_be_moved_none_is(bool otherDisk, bool givingBack)
    {
        _otherDisk = otherDisk;
        for (int when = 1; when <= Files.Length; when++)
        {
            if (givingBack) Take();
            var before = Snapshot();
            Fails(when, new IOException("in use"));
            Assert.Contains("lo he dejado como estaba", Assert.Throws<ModException>(() => { if (givingBack) GiveBack(); else Take(); }).Message);
            _moving = () => { };
            Assert.Equal(before, Snapshot());
            Assert.Equal(givingBack ? [true] : [], Open().All().Select(m => m.Complete));
            if (givingBack) GiveBack();
        }
    }

    [Theory, InlineData(false), InlineData(true)]
    public void What_cannot_be_undone_either_can_be_given_back_later(bool givingBack)
    {
        var before = Snapshot();
        if (givingBack) Take();
        Fails(2, new UnauthorizedAccessException("in use"), always: true);
        Assert.Contains("a medias", Assert.Throws<ModException>(() => { if (givingBack) GiveBack(); else Take(); }).Message);
        _moving = () => { };
        Assert.False(Open().All().Single().Complete);
        GiveBack();
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Of_one_that_was_being_copied_the_whole_one_counts()
    {
        var before = Snapshot();
        _otherDisk = true;
        Take();
        var kept = Path.Combine(Directory.GetDirectories(Store).Single(), "files");
        SafeFile.Copy(Path.Combine(kept, Files[0]), Path.Combine(Game, Files[0])); // not deleted yet
        Directory.CreateDirectory(Path.Combine(Game, "bin"));
        File.Move(Path.Combine(kept, Files[2]), Path.Combine(Game, Files[2])); // not whole there yet
        File.WriteAllText(SafeFile.Draft(Path.Combine(kept, Files[2])), "half");
        Assert.Equal(2, Open().All().Single().Files.Count);
        GiveBack();
        Assert.Equal(before, Snapshot());
        Assert.Empty(Open().All());
    }

    [Fact]
    public void Nothing_is_written_over_when_it_comes_back()
    {
        Take();
        Write(Files[2], "of another mod");
        var before = Snapshot();
        Assert.Contains("hay otro dxgi.dll", Assert.Throws<ModException>(() => GiveBack()).Message);
        Assert.Contains("está «Sharp»", Assert.Throws<ModException>(() => Open().GiveBack(Open().All().Single(), f => f.EndsWith("Cool.pak") ? "Sharp" : null)).Message);
        Assert.Equal(before, Snapshot());
        Assert.True(Open().All().Single() is { Complete: true, Files.Count: 3 });
    }

    [Fact]
    public void It_goes_where_Steam_has_the_game_now()
    {
        var before = Snapshot();
        Take(Open(ofSteam: true));
        var moved = Path.Combine(_root, "another disk", "game");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        Directory.Move(Game, moved);
        var error = Assert.Throws<ModException>(() => GiveBack()).Message; // Steam does not answer
        Assert.Contains("No encuentro la carpeta del juego", error);
        Assert.Contains(Path.GetDirectoryName(Directory.GetFiles(Store, "dxgi.dll", SearchOption.AllDirectories).Single())![..^4], error); // nothing is lost
        GiveBack(Open(moved, ofSteam: true));
        Assert.Equal(before, Snapshot(moved));
    }

    [Fact]
    public void What_Steam_knows_nothing_of_goes_where_it_was()
    {
        var before = Snapshot();
        Take();
        GiveBack(Open(Path.Combine(_root, "elsewhere"), ofSteam: true));
        Assert.Equal(before, Snapshot());
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("null")] [InlineData("{}")]
    public void Without_its_record_it_can_be_given_back_too(string? record)
    {
        var before = Snapshot();
        Take();
        var path = Directory.GetFiles(Store, "away.json", SearchOption.AllDirectories).Single();
        if (record is null) File.Delete(path); else File.WriteAllText(path, record);
        Assert.Equal(3, Open().All().Single().Files.Count);
        GiveBack();
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Nothing_is_moved_if_there_is_no_room()
    {
        if (OperatingSystem.IsWindows()) return; // there a file takes all that it says it does
        _otherDisk = true;
        using (var huge = File.OpenWrite(Path.Combine(Game, Files[0]))) huge.SetLength(10_000_000_000_000);
        Assert.Contains("No cabe: ocupa 10000", Assert.Throws<ModException>(() => Take()).Message);
        Assert.Empty(Open().All());
        Assert.True(File.Exists(Path.Combine(Game, Files[0])));
        _otherDisk = false; // there is nothing to copy
        Take();
        Assert.Single(Open().All());
    }

    [Fact]
    public void Goes_through_no_link()
    {
        var (mods, real) = (Path.Combine(Game, "Paks", "~mods"), Path.Combine(_root, "real"));
        void Link(string to) => Directory.CreateSymbolicLink(mods, to);
        Take();
        Directory.CreateDirectory(real);
        try { Link(real); }
        catch (IOException) when (OperatingSystem.IsWindows()) { return; } // Windows keeps links for administrators and developers
        Assert.Contains("«~mods» es un enlace", Assert.Throws<ModException>(() => GiveBack()).Message);
        Assert.Empty(Directory.GetFileSystemEntries(real));
        Directory.Delete(mods);
        GiveBack();
        Directory.Delete(real);
        Directory.Move(mods, real);
        Link(real);
        Assert.Contains("«~mods» es un enlace", Assert.Throws<ModException>(() => Take()).Message);
        Assert.Empty(Open().All());
        Assert.DoesNotContain(Folders.Below(Path.Combine(Game, "Paks")), f => f.Contains("Cool"));
        Assert.Equal(2, Folders.Below(mods).Count()); // unless it is what was asked for
    }

    [Fact]
    public void The_last_one_that_was_taken_out_comes_first()
    {
        Open().Take("One", null, [Files[0]]);
        Thread.Sleep(5);
        Open().Take("Two", null, [Files[2]]);
        Assert.Equal(["Two", "One"], Open().All().Select(m => m.Name));
        Assert.Empty(new Shelf(Path.Combine(_root, "nowhere"), Game, false).All());
    }
}
