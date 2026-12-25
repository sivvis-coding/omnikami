using Avalonia.Headless.XUnit;

namespace SoraKami.App.Tests;

public class StartTests
{
    [AvaloniaFact]
    public async Task It_can_start_by_itself()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        Assert.Equal("Arrancar con Windows: no", settings.StartText);
        await settings.ToggleStartCommand.ExecuteAsync(null);
        Assert.Equal("Arrancar con Windows: sí", settings.StartText);
        Assert.True(settings.Starts);
        Assert.Equal("", settings.Problems);
        await settings.ToggleStartCommand.ExecuteAsync(null);
        Assert.Equal("Arrancar con Windows: no", settings.StartText);

        Assert.False(settings.StartsLate);
    }

    [AvaloniaFact]
    public async Task In_Xbox_mode_the_player_has_to_say_it_to_Windows()
    {
        using var s = new Stage();
        s.Handheld.HasXboxMode = true;
        s.Show();
        var settings = s.Main.Settings;
        s.Main.ToSettingsCommand.Execute(null);
        Assert.False(settings.StartsLate);
        await settings.ToggleStartCommand.ExecuteAsync(null);
        Assert.True(settings.StartsLate);
        Assert.EndsWith("Pulsa «Arrancar también en el modo Xbox».", settings.Problems);
        s.Settle();
        s.Shot("start-xbox");
        await settings.StartInXboxModeCommand.ExecuteAsync(null);
        Assert.Equal(["startup list"], s.Handheld.Opened);
        Assert.StartsWith("En la lista que se ha abierto, busca SoraKami", settings.Problems);
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public async Task It_does_not_say_that_it_is_off_when_Windows_keeps_it_on(bool xbox)
    {
        using var s = new Stage();
        s.Handheld.HasXboxMode = xbox;
        s.Show();
        await s.Main.Settings.ToggleStartCommand.ExecuteAsync(null);
        s.Handheld.Stuck = true;
        await s.Main.Settings.ToggleStartCommand.ExecuteAsync(null);
        Assert.Equal("Arrancar con Windows: sí", s.Main.Settings.StartText);
        Assert.Contains("seguirá arrancando", s.Main.Settings.Problems);
    }

    [AvaloniaFact]
    public void It_says_when_Windows_opened_it_and_where()
    {
        using var s = new Stage().Show();
        Assert.Equal("", s.Main.Settings.AloneText);
        s.Main.Settings.OpenedAlone(new(2026, 12, 24, 9, 5, 0));
        Assert.Equal("Windows ha abierto SoraKami a las 09:05.", s.Main.Settings.AloneText);
        s.Handheld.InXboxMode = true;
        s.Main.Settings.OpenedAlone(new(2026, 12, 24, 19, 2, 0));
        Assert.Equal("Windows ha abierto SoraKami a las 19:02, en el modo Xbox.", s.Main.Settings.AloneText);
        s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        s.Shot("alone");
    }
}
