using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>Calling SoraKami with the gamepad, from a game or from anywhere.</summary>
public class CallTests
{
    /// <summary>Goes to the button and presses it, and gives what tells what the player has pressed. Null when nobody is listening.</summary>
    private static Func<Action<Call, Chosen>?> Ask(Stage s)
    {
        Action<Call, Chosen>? told = null;
        s.Main.Library.Learn = to => told = to;
        s.Window!.GetVisualDescendants().OfType<Button>().Single(b => (b.Content as string)?.StartsWith("Llamarme jugando") == true).Focus();
        s.Press(Pad.A);
        return () => told;
    }

    [AvaloniaFact]
    public void The_player_holds_what_they_want_and_it_is_remembered()
    {
        using var s = new Stage().Show();
        var library = s.Main.Library;
        Assert.Equal("Llamarme jugando: Menú + LB", library.CallText);
        var told = Ask(s);
        Assert.Equal((true, "Escuchando…"), (library.Learning, library.CallText));
        s.Shot("learning");
        s.Press(Pad.X, Pad.B, Pad.Y, Pad.A, Pad.LB); // they are being chosen, so they do nothing else
        Assert.True(library.Learning);
        Assert.Empty(s.Handheld.Opened);
        told()!(new(0x0220), Chosen.Fine);
        s.Settle();
        Assert.Equal((false, "Llamarme jugando: Vista + RB", "Guardado: mantén Vista + RB y vendré."), (library.Learning, library.CallText, library.Problems));
        Ask(s)()!(new(0, 0x78), Chosen.Fine);
        s.Settle();
        Assert.Equal(("Llamarme jugando: F9", "Guardado: pulsa F9 y vendré."), (library.CallText, library.Problems));
        s.Shot("learned");
        using var later = new GameHub(s.Handheld, [Stage.Full]);
        Assert.Equal(new Call(0, 0x78), later.CallWith);
    }

    [AvaloniaFact]
    public void What_cannot_be_is_said_and_the_one_before_stays()
    {
        using var s = new Stage();
        s.Handheld.HasXboxMode = true;
        s.Show();
        var library = s.Main.Library;
        Ask(s)()!(new(0, 'W'), Chosen.OfTheGames);
        s.Settle();
        Assert.StartsWith("La tecla W sola la usan los juegos.", library.Problems);
        Ask(s)()!(new(0, 'K', Call.Ctrl | Call.Shift), Chosen.Taken);
        s.Settle();
        Assert.StartsWith("Ctrl + Mayús + K ya lo usa otro programa.", library.Problems);
        Assert.Equal("Llamarme jugando: Menú + LB", library.CallText);
        Ask(s)()!(new(0x0030), Chosen.Fine);
        s.Settle();
        Assert.Contains("en el modo Xbox, Vista + Menú también hace de botón Xbox", library.Problems);
    }

    [AvaloniaFact]
    public void It_does_not_listen_for_ever()
    {
        using var s = new Stage().Show();
        var library = s.Main.Library;
        library.LearnFor = TimeSpan.FromMilliseconds(30);
        var told = Ask(s);
        s.Until(() => !library.Learning);
        Assert.Null(told());
        Assert.Equal("", library.Problems);
        library.LearnFor = TimeSpan.FromMinutes(1);
        told = Ask(s);
        var late = told()!;
        s.Main.Away(); // to another window
        Assert.False(library.Learning);
        late(new(0x0220), Chosen.Fine);
        s.Settle();
        Assert.Equal("Llamarme jugando: Menú + LB", library.CallText);
    }

    [AvaloniaTheory, InlineData("""{"Buttons":16}"""), InlineData("""{"Buttons":0,"Key":87}"""), InlineData("nothing"), InlineData("""{"CallWith":3}""")]
    public void What_somebody_else_wrote_there_does_no_harm(string saved)
    {
        using var s = new Stage();
        File.WriteAllText(Path.Combine(s.Handheld.DataFolder, "call.json"), saved);
        Assert.Equal(Call.Default, s.Hub.CallWith);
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
