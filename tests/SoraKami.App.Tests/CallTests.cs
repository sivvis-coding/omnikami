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
    private static Func<Action<Call, Chosen>?> Ask(Stage s, string button = "Llamarme jugando")
    {
        Action<Call, Chosen>? told = null;
        s.Main.Settings.Learn = to => told = to;
        if (s.Main.Screen != s.Main.Settings) s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        s.Window!.GetVisualDescendants().OfType<Button>().Single(b => (b.Content as string)?.StartsWith(button) == true).Focus();
        s.Press(Pad.A);
        return () => told;
    }

    [AvaloniaFact]
    public void The_player_holds_what_they_want_and_it_is_remembered()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        Assert.Equal("Llamarme jugando: Menú + LB", settings.CallText);
        var told = Ask(s);
        Assert.Equal((CallFor.Open, "Escuchando…"), (settings.Learning, settings.CallText));
        s.Shot("learning");
        s.Press(Pad.X, Pad.B, Pad.Y, Pad.A, Pad.LB); // they are being chosen, so they do nothing else
        Assert.NotNull(settings.Learning);
        Assert.Empty(s.Handheld.Opened);
        told()!(new(0x0220), Chosen.Fine);
        s.Settle();
        Assert.Equal((null, "Llamarme jugando: Vista + RB", "Guardado: mantén Vista + RB y vendré."), (settings.Learning, settings.CallText, settings.Problems));
        Ask(s)()!(new(0, 0x78), Chosen.Fine);
        s.Settle();
        Assert.Equal(("Llamarme jugando: F9", "Guardado: pulsa F9 y vendré."), (settings.CallText, settings.Problems));
        s.Shot("learned");
        using var later = new GameHub(s.Handheld, [Stage.Full]);
        Assert.Equal(new Call(0, 0x78), later.Calls.Open);
    }

    [AvaloniaFact]
    public void What_cannot_be_is_said_and_the_one_before_stays()
    {
        using var s = new Stage();
        s.Handheld.HasXboxMode = true;
        s.Show();
        var settings = s.Main.Settings;
        Ask(s)()!(new(0, 'W'), Chosen.OfTheGames);
        s.Settle();
        Assert.StartsWith("W es de los juegos.", settings.Problems);
        Ask(s)()!(new(0, 'K', Call.Ctrl | Call.Shift), Chosen.Taken);
        s.Settle();
        Assert.StartsWith("Ctrl + Mayús + K ya lo usa otro programa.", settings.Problems);
        Assert.Equal("Llamarme jugando: Menú + LB", settings.CallText);
        Ask(s)()!(new(0x0030), Chosen.Fine);
        s.Settle();
        Assert.Contains("en el modo Xbox, Vista + Menú también hace de botón Xbox", settings.Problems);
        s.Shot("call-xbox");
        Assert.True(settings.CallsXboxToo);
        s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Cambiar a Menú + LB").Focus();
        s.Press(Pad.A);
        Assert.Equal((false, "Llamarme jugando: Menú + LB", "Guardado: mantén Menú + LB y vendré."), (settings.CallsXboxToo, settings.CallText, settings.Problems));
    }

    [AvaloniaFact]
    public void It_does_not_listen_for_ever()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        settings.LearnFor = TimeSpan.FromMilliseconds(30);
        var told = Ask(s);
        s.Until(() => settings.Learning is null);
        Assert.Null(told());
        Assert.Equal("", settings.Problems);
        settings.LearnFor = TimeSpan.FromMinutes(1);
        told = Ask(s);
        var late = told()!;
        s.Main.Away(); // to another window
        Assert.Null(settings.Learning);
        late(new(0x0220), Chosen.Fine);
        s.Settle();
        Assert.Equal("Llamarme jugando: Menú + LB", settings.CallText);
    }

    [AvaloniaFact]
    public void There_is_another_one_to_talk_and_it_can_be_taken_out()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        Assert.Equal(("Hablarme jugando: sin botón", false), (settings.TalkText, settings.CanForgetTalk));
        var told = Ask(s, "Hablarme jugando");
        Assert.Equal((CallFor.Talk, "Escuchando…", "Llamarme jugando: Menú + LB"), (settings.Learning, settings.TalkText, settings.CallText));
        told()!(new(0x0310), Chosen.Fine);
        s.Settle();
        Assert.Equal("Menú + LB + RB se pisa con Menú + LB, que es para abrirme. Elige otra cosa.", settings.Problems);
        Assert.False(settings.CanForgetTalk);
        Ask(s, "Hablarme jugando")()!(new(0, 0x79), Chosen.Fine);
        s.Settle();
        Assert.Equal(("Hablarme jugando: F10", "Guardado: pulsa F10 y te escucho."), (settings.TalkText, settings.Problems));
        s.Shot("calls");
        Ask(s)()!(new(0, 0x79), Chosen.Fine);
        s.Settle();
        Assert.Equal("F10 se pisa con F10, que es para hablarme. Elige otra cosa.", settings.Problems);
        settings.ForgetTalkCommand.Execute(null);
        using var later = new GameHub(s.Handheld, [Stage.Full]);
        Assert.Equal(Calls.Default, later.Calls);
    }

    [AvaloniaTheory, InlineData("""{"Open":{"Buttons":16}}"""), InlineData("""{"Open":{"Buttons":0,"Key":87}}"""), InlineData("""{"Open":null}"""), InlineData("""{"Open":{"Buttons":272},"Talk":{"Buttons":784}}"""), InlineData("nothing"), InlineData("""{"CallWith":3}""")]
    public void What_somebody_else_wrote_there_does_no_harm(string saved)
    {
        using var s = new Stage();
        File.WriteAllText(Path.Combine(s.Handheld.DataFolder, "call.json"), saved);
        Assert.Equal(Calls.Default, s.Hub.Calls);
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
        void Call(bool playing) { panel.Call(CallFor.Open, whole, playing, () => { opened++; whole.Show(); whole.Activate(); }); s.Settle(); }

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
