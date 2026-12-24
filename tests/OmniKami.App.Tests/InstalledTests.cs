using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using OmniKami.Windows;

namespace OmniKami.App.Tests;

public class InstalledTests
{
    private static string[] Listed(Stage s) => [.. s.Main.Library.Games.Select(g => g.Name)];
    private static bool Says(Stage s, string text) => s.Window!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.StartsWith(text) == true);
    private static void Look(Stage s) { for (int i = 0; i < 30; i++) s.Hub.Tick(); s.Settle(); }

    [AvaloniaFact]
    public void Only_what_is_installed_is_on_the_list()
    {
        using var s = new Stage();
        s.Handheld.Library.RemoveAll(g => g.Name == "Full"); // it has a folder in games/ all the same
        s.Hub.Reload();
        s.Show();
        Assert.Equal(["Plain"], Listed(s));
        Assert.False(Says(s, "Aquí salen los juegos"));
    }

    [AvaloniaFact]
    public void With_none_it_says_how_to_have_one()
    {
        using var s = new Stage();
        s.Handheld.Library.Clear();
        s.Hub.Reload();
        s.Show();
        Assert.Empty(Listed(s));
        Assert.True(Says(s, "Aquí salen los juegos"));
        s.Shot("empty");
    }

    [AvaloniaFact]
    public void One_from_another_shop_is_there_while_its_program_is()
    {
        using var s = new Stage();
        s.Handheld.Library.Clear();
        s.Hub.Reload();
        s.Show();
        s.StartGame("Full");
        Assert.Equal(["Full"], Listed(s));
        s.CloseGame();
        Assert.Equal(["Full"], Listed(s));
        File.Delete(Path.Combine(s.Root, "steam", "Full", "bin", "Full.exe"));
        s.Main.Shown = false;
        s.Main.Shown = true;
        Assert.Empty(Listed(s));
    }

    [AvaloniaFact]
    public void Games_come_and_go_while_it_is_open()
    {
        using var s = new Stage().Show();
        var folder = Path.Combine(s.Root, "steam", "Another");
        Directory.CreateDirectory(folder);
        s.Handheld.Library.Add(new(3, "Another", folder, "1"));
        s.Handheld.Library.RemoveAll(g => g.Name == "Plain");
        Look(s);
        Assert.Equal(["Full", "Another"], Listed(s));
        s.Press(Pad.A); // the gamepad has not lost its place
        Assert.Equal("Full", s.Game.Game.Profile.Name);

        s.Handheld.Running.Add(new(8, Path.Combine(folder, "Another.exe"), 1, true, true));
        s.Hub.Tick();
        Assert.Equal("Another", s.Hub.Active?.Profile.Name);
    }
}
