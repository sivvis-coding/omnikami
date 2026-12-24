namespace SoraKami.App.Tests;

public class HomeTests : InFolder
{
    private string Before => Path.Combine(_root, "OmniKami");
    private string Home => Path.Combine(_root, "SoraKami");

    [Fact]
    public void What_was_kept_under_the_old_name_comes_along()
    {
        Directory.CreateDirectory(Path.Combine(Before, "voice"));
        File.WriteAllText(Path.Combine(Before, "games.json"), "mine");
        Assert.Equal(Home, WindowsHandheld.Home(_root));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Home, "games.json")));
        Assert.False(Directory.Exists(Before));
        Assert.Equal(Home, WindowsHandheld.Home(_root)); // and the next times
    }

    [Fact]
    public void There_is_nothing_to_bring_the_first_time() => Assert.Equal(Home, WindowsHandheld.Home(_root));

    [Fact]
    public void What_is_already_here_is_not_touched()
    {
        foreach (var (folder, text) in new[] { (Before, "old"), (Home, "new") }) File.WriteAllText(Path.Combine(Directory.CreateDirectory(folder).FullName, "games.json"), text);
        Assert.Equal(Home, WindowsHandheld.Home(_root));
        Assert.Equal("new", File.ReadAllText(Path.Combine(Home, "games.json")));
    }

    [Fact]
    public void What_the_player_has_put_there_does_not_hide_what_was_kept()
    {
        foreach (var file in new[] { Path.Combine(Before, "games.json"), Path.Combine(Home, "games", "mine", "game.json"), Path.Combine(Home, "nexus-key.txt") })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "x");
        }
        Assert.Equal(Home, WindowsHandheld.Home(_root));
        foreach (var file in new[] { "games.json", "games/mine/game.json", "nexus-key.txt" }) Assert.True(File.Exists(Path.Combine(Home, file)), file);
    }

    [Fact]
    public void What_is_twice_is_not_written_over()
    {
        foreach (var folder in new[] { Before, Home }) File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "games")).FullName, "a.json"), folder);
        Assert.Equal(Before, WindowsHandheld.Home(_root));
        foreach (var folder in new[] { Before, Home }) Assert.Equal(folder, File.ReadAllText(Path.Combine(folder, "games", "a.json")));
    }

    [Fact]
    public void While_Windows_does_not_let_go_of_it_it_is_used_where_it_is()
    {
        if (!OperatingSystem.IsWindows()) return; // the others let it be moved
        using var open = File.Create(Path.Combine(Directory.CreateDirectory(Before).FullName, "driver-undo.json"));
        Assert.Equal(Before, WindowsHandheld.Home(_root));
        Assert.False(Directory.Exists(Home)); // or the next time it would look as if there were nothing to bring
    }
}
