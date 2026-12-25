using Avalonia.Headless.XUnit;

namespace SoraKami.App.Tests;

/// <summary>How long what is said at the bottom of the window stays there.</summary>
public class MessageTests
{
    [AvaloniaFact]
    public void That_it_does_not_measure_is_said_only_while_it_is_so()
    {
        const string Why = "warning: PresentMon requires elevated privilege";
        using var s = new Stage().Show();
        s.StartGame("Full");
        s.Handheld.BreakMeasuring("He dejado de medir los FPS.", Why);
        s.Settle();
        Assert.Equal("He dejado de medir los FPS. Lo intento otra vez.", s.Main.Toast);
        Assert.Single(Facts.Now(s.Hub), f => f.Contains(Why)); // for whoever mends it
        s.Hub.Tick();
        s.Settle();
        Assert.StartsWith("He dejado de medir", s.Main.Toast); // it has only begun to try
        s.Handheld.Draw(s.Handheld.Play(1).First());
        s.Settle();
        Assert.Equal("", s.Main.Toast);

        for (int i = 0; i < 2; i++) { s.Handheld.BreakMeasuring("He dejado de medir los FPS.", Why); s.Hub.Tick(); s.Settle(); }
        Assert.EndsWith("cierra el juego y ábrelo otra vez.", s.Main.Toast);
        Assert.Single(Facts.Now(s.Hub), f => f.Contains(Why));
        s.CloseGame();
        Assert.Equal("", s.Main.Toast);
    }

    [AvaloniaFact]
    public void A_message_goes_with_what_it_was_about()
    {
        using var s = new Stage().Show();
        s.Main.Library.OpenCommand.Execute(s.Main.Library.Games.First(g => g.Name == "Full"));
        s.Settle();
        s.Main.Say("Hecho.");
        s.Main.LeaveCommand.Execute(null);
        Assert.Equal("", s.Main.Toast);
        s.Main.Library.OpenCommand.Execute(s.Main.Library.Games.First(g => g.Name == "Full"));
        s.Settle();
        s.Main.Say("Hecho.");
        s.StartGame("Plain"); // nobody has pressed anything
        Assert.Equal(("Plain", ""), (s.Game.Name, s.Main.Toast));

        s.Hub.Tell("De este juego.");
        s.Handheld.Running.Clear();
        s.StartGame("Full", 8);
        s.Hub.Tick();
        s.Settle();
        Assert.Equal(("Full", ""), (s.Game.Name, s.Main.Toast));

        s.CloseGame();
        s.Hub.Tell("De ninguno.");
        s.StartGame("Plain", 9);
        Assert.Equal(("Plain", "De ninguno."), (s.Game.Name, s.Main.Toast)); // they may not have seen it yet
        s.Main.LeaveCommand.Execute(null);
        Assert.Equal("", s.Main.Toast);
    }
}
