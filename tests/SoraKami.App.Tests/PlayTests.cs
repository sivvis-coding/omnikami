using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>Opening a game from here.</summary>
public class PlayTests
{
    private static Button Play(Stage s) => s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PlayButton");

    [AvaloniaFact]
    public void One_of_Steam_is_opened_by_Steam()
    {
        using var s = new Stage().Show();
        s.Press(Pad.A);
        Assert.True(Play(s).IsEffectivelyVisible);
        s.Shot("play");
        Play(s).Command!.Execute(null);
        Assert.Equal(["steam 1"], s.Handheld.Opened);
        Assert.StartsWith("Abriendo Full…", s.Main.Toast);
        s.Press(Pad.X); // it is on its way
        Assert.Single(s.Handheld.Opened);
        s.StartGame("Full");
        Assert.False(Play(s).IsEffectivelyVisible);
        s.Press(Pad.X);
        Assert.Single(s.Handheld.Opened);
        s.CloseGame();
        Assert.True(Play(s).IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void X_opens_the_chosen_one_from_the_list()
    {
        using var s = new Stage().Show();
        s.Press(Pad.Right);
        var name = (s.Focused!.DataContext as GameTile)!.Name;
        s.Press(Pad.X);
        Assert.Equal([name == "Full" ? "steam 1" : "steam 2"], s.Handheld.Opened);
        Assert.Equal(name, s.Game.Name);
        s.Press(Pad.B, Pad.B);
        Assert.Equal(name, (s.Focused!.DataContext as GameTile)?.Name);
        s.Press(Pad.X); // it is on its way, whichever page it is asked from
        Assert.Single(s.Handheld.Opened);
        s.Press(Pad.B, Pad.B);
        s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Salir de SoraKami").Focus();
        s.Press(Pad.X); // no game is chosen
        Assert.Single(s.Handheld.Opened);
    }

    [AvaloniaFact]
    public void One_that_is_not_of_Steam_is_opened_from_where_it_was_seen()
    {
        using var s = new Stage().Show();
        var exe = Path.Combine(s.Root, "Mine.exe");
        File.WriteAllText(exe, "");
        s.Main.Library.AddCommand.Execute(new ProgramTile(new(9, exe, 1, true, true)));
        s.Settle();
        s.Handheld.Plays = _ => throw new System.ComponentModel.Win32Exception(5, "Access is denied.");
        s.Press(Pad.X);
        Assert.Contains("Access is denied.", s.Main.Toast);
        s.Handheld.Plays = _ => { };
        s.Press(Pad.X); // it did not open, so there is nothing to wait for
        Assert.Equal([exe], s.Handheld.Opened);
        File.Delete(exe);
        s.Game.Look();
        s.Settle();
        Assert.False(Play(s).IsEffectivelyVisible);
    }
}
