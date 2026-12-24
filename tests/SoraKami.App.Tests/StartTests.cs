using Avalonia.Headless.XUnit;

namespace SoraKami.App.Tests;

public class StartTests
{
    [AvaloniaFact]
    public async Task It_can_start_by_itself()
    {
        using var s = new Stage().Show();
        var library = s.Main.Library;
        Assert.Equal("Arrancar con Windows: no", library.StartText);
        await library.ToggleStartCommand.ExecuteAsync(null);
        Assert.Equal("Arrancar con Windows: sí", library.StartText);
        Assert.True(library.Starts);
        Assert.Equal("", library.Problems);
        await library.ToggleStartCommand.ExecuteAsync(null);
        Assert.Equal("Arrancar con Windows: no", library.StartText);

        Assert.False(library.StartsLate);
    }

    [AvaloniaFact]
    public async Task In_Xbox_mode_the_player_has_to_say_it_to_Windows()
    {
        using var s = new Stage();
        s.Handheld.HasXboxMode = true;
        s.Show();
        var library = s.Main.Library;
        Assert.False(library.StartsLate);
        await library.ToggleStartCommand.ExecuteAsync(null);
        Assert.True(library.StartsLate);
        Assert.EndsWith("Pulsa «Arrancar también en el modo Xbox».", library.Problems);
        s.Settle();
        s.Shot("start-xbox");
        await library.StartInXboxModeCommand.ExecuteAsync(null);
        Assert.Equal(["startup list"], s.Handheld.Opened);
        Assert.StartsWith("En la lista que se ha abierto, busca SoraKami", library.Problems);
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public async Task It_does_not_say_that_it_is_off_when_Windows_keeps_it_on(bool xbox)
    {
        using var s = new Stage();
        s.Handheld.HasXboxMode = xbox;
        s.Show();
        await s.Main.Library.ToggleStartCommand.ExecuteAsync(null);
        s.Handheld.Stuck = true;
        await s.Main.Library.ToggleStartCommand.ExecuteAsync(null);
        Assert.Equal("Arrancar con Windows: sí", s.Main.Library.StartText);
        Assert.Contains("seguirá arrancando", s.Main.Library.Problems);
    }

    [AvaloniaFact]
    public void It_says_when_Windows_opened_it_and_where()
    {
        using var s = new Stage().Show();
        Assert.Equal("", s.Main.Library.AloneText);
        s.Main.Library.OpenedAlone(new(2026, 12, 24, 9, 5, 0));
        Assert.Equal("Windows ha abierto SoraKami a las 09:05.", s.Main.Library.AloneText);
        s.Handheld.InXboxMode = true;
        s.Main.Library.OpenedAlone(new(2026, 12, 24, 19, 2, 0));
        Assert.Equal("Windows ha abierto SoraKami a las 19:02, en el modo Xbox.", s.Main.Library.AloneText);
        s.Settle();
        s.Shot("alone");
    }
}
