using Avalonia.Headless.XUnit;
using SoraKami.App.Views;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>Calling SoraKami with the gamepad, from a game or from anywhere.</summary>
public class CallTests
{
    [AvaloniaFact]
    public void The_player_chooses_the_buttons_and_they_are_remembered()
    {
        using var s = new Stage().Show();
        var library = s.Main.Library;
        Assert.Equal("Llamarme jugando: Menú + LB", library.CallText);
        List<string> seen = [];
        for (int i = 0; i < 6; i++) { library.ChangeCallCommand.Execute(null); seen.Add(library.CallText); }
        Assert.Equal(6, seen.Distinct().Count());
        Assert.Equal("Llamarme jugando: Menú + LB", seen[^1]);
        library.ChangeCallCommand.Execute(null);
        using var later = new GameHub(s.Handheld, [Stage.Full]);
        Assert.Equal(Combination.MenuRB, later.CallWith);
    }

    [AvaloniaFact]
    public void Those_that_are_also_the_Xbox_button_are_said()
    {
        using var s = new Stage();
        s.Handheld.HasXboxMode = true;
        s.Hub.CallWith = Combination.BothSticks;
        s.Show();
        s.Main.Library.ChangeCallCommand.Execute(null);
        Assert.StartsWith("En el modo Xbox, Vista + Menú también hace de botón Xbox", s.Main.Library.Problems);
        s.Settle();
        s.Shot("call");
        s.Main.Library.ChangeCallCommand.Execute(null);
        Assert.Equal("", s.Main.Library.Problems);
    }

    [AvaloniaFact]
    public void What_somebody_else_wrote_there_does_no_harm()
    {
        using var s = new Stage();
        File.WriteAllText(Path.Combine(s.Handheld.DataFolder, "buttons.json"), """{"CallWith":99}""");
        Assert.Equal(Combination.MenuLB, s.Hub.CallWith);
    }

    [AvaloniaFact]
    public void The_panel_and_the_window_are_never_one_over_the_other()
    {
        using var s = new Stage().Show();
        var whole = s.Window!;
        s.ShowWidget();
        var panel = (WidgetWindow)s.Window!;
        panel.Leave();
        int opened = 0;
        void Call(bool playing) { panel.Call(whole, playing, () => { opened++; whole.Show(); whole.Activate(); }); s.Settle(); }

        whole.Activate();
        s.Settle();
        Call(playing: true); // the window is in front: back to the game
        Assert.Equal((false, false), (whole.IsVisible, panel.IsVisible));
        Call(playing: true);
        Assert.Equal((false, true), (whole.IsVisible, panel.IsVisible));
        Call(playing: true);
        Assert.Equal((false, false, 0), (whole.IsVisible, panel.IsVisible, opened));
        Call(playing: false); // nothing to be beside of
        Assert.Equal((true, false, 1), (whole.IsVisible, panel.IsVisible, opened));
        Call(playing: false);
        Assert.Equal((false, false, 1), (whole.IsVisible, panel.IsVisible, opened));
    }
}
