using Avalonia.Headless.XUnit;
using SoraKami.App.Models;
using SoraKami.Trophies;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>The trophies that the player already has on Steam.</summary>
public class UnlockedTests
{
    private static TrophiesModel Open(Stage s)
    {
        s.Press(Pad.A, Pad.LB);
        s.Until(() => s.Game.Trophies.Score == "2 de 3");
        return s.Game.Trophies;
    }

    [AvaloniaFact]
    public void They_are_marked_by_themselves()
    {
        using var s = new Stage();
        s.Handheld.Has.UnionWith(["B", "c", "C", "Unknown"]);
        s.Show();
        var t = Open(s);
        Assert.Equal("He marcado 2 trofeos que ya tienes en Steam.", s.Main.Toast);
        Assert.Equal(["A"], t.Rows.Select(r => r.Id));
        t.PickCommand.Execute("Done");
        Assert.Equal(["B", "C"], t.Rows.Select(r => r.Id).Order());
        t.Selected = t.Rows.Single(r => r.Id == "B");
        Assert.Equal("10 de 10", t.Counter);
        t.ToggleDoneCommand.Execute(null);
        Assert.True(t.Done);
        Assert.StartsWith("Steam dice que ya lo tienes", s.Main.Toast);
        t.CountCommand.Execute("-1");
        Assert.Equal(("10 de 10", true), (t.Counter, t.Done));
        s.Settle();
        s.Shot("unlocked");
    }

    [AvaloniaFact]
    public void Those_won_while_playing_are_there_afterwards_and_no_mark_is_lost()
    {
        using var s = new Stage();
        s.Handheld.Has.Add("C");
        s.Show();
        s.Press(Pad.A, Pad.LB);
        s.Until(() => s.Game.Trophies.Score == "1 de 3");
        var t = s.Game.Trophies;
        t.Selected = t.Rows.Single(r => r.Id == "A");
        t.ToggleDoneCommand.Execute(null); // on another machine, say
        s.StartGame("Full");
        s.Handheld.Has.Clear();
        s.Handheld.Has.Add("B");
        s.CloseGame();
        s.Until(() => t.Score == "3 de 3");
        Assert.Equal("He marcado un trofeo que ya tienes en Steam.", s.Main.Toast);
    }
}
