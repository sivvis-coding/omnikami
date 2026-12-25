using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using SoraKami.App.Views;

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

    [AvaloniaFact]
    public void In_Xbox_mode_it_says_how_far_a_call_gets()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        settings.OpenedAlone(DateTime.Now);
        settings.HearsOutside = true;
        Assert.Equal("", settings.HeardText); // on the desktop it is seen
        settings.HearsOutside = false;
        s.Handheld.InXboxMode = true;
        settings.OpenedAlone(DateTime.Now);
        Assert.Equal("Con otra cosa delante, aún no me ha llegado ningún botón del mando.", settings.HeardText);
        settings.HearsOutside = true;
        Assert.Equal("Los botones del mando me llegan, pero aún no me has llamado con Menú + LB.", settings.HeardText);
        s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        s.Shot("heard");
        settings.Came(new(2026, 12, 25, 9, 5, 0), front: false);
        Assert.Equal("Me has llamado a las 09:05, pero Windows no me ha dejado ponerme delante.", settings.HeardText);
        settings.Came(new(2026, 12, 25, 9, 6, 0), front: true);
        Assert.Equal("Me has llamado a las 09:06 y he venido.", settings.HeardText);
    }

    [AvaloniaFact]
    public async Task Once_it_has_started_in_Xbox_mode_there_is_no_step_left()
    {
        using var s = new Stage();
        s.Handheld.HasXboxMode = true;
        s.Show();
        var settings = s.Main.Settings;
        await settings.ToggleStartCommand.ExecuteAsync(null);
        Assert.Null(settings.OpenedAlone(DateTime.Now)); // on the desktop there is an icon
        Assert.Equal((true, false), (settings.StartsLate, settings.StartsInXboxMode));
        s.Handheld.InXboxMode = true;
        Assert.Equal("SoraKami está listo. Mantén Menú + LB para llamarme.", settings.OpenedAlone(DateTime.Now));
        Assert.Equal((false, true), (settings.StartsLate, settings.StartsInXboxMode));
        s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        s.Shot("start-xbox-done");
        using var later = new GameHub(s.Handheld, [Stage.Full]);
        Assert.True(later.StartedInXboxMode);

        await settings.ToggleStartCommand.ExecuteAsync(null);
        await settings.ToggleStartCommand.ExecuteAsync(null);
        Assert.True(settings.StartsLate); // whoever turns it off and on again begins again
    }

    [AvaloniaFact]
    public void The_notice_does_not_take_the_controls_and_goes_away()
    {
        using var s = new Stage().Show();
        var notice = new NoticeWindow("SoraKami está listo. Mantén Menú + LB para llamarme.", TimeSpan.FromMilliseconds(300));
        Assert.Equal((false, true, false), (notice.ShowActivated, notice.Topmost, notice.Focusable));
        bool closed = false;
        notice.Closed += (_, _) => closed = true;
        notice.Show();
        if (Environment.GetEnvironmentVariable("SORAKAMI_SHOTS") is { Length: > 0 } folder) { s.Settle(); notice.CaptureRenderedFrame()!.Save(Path.Combine(Directory.CreateDirectory(folder).FullName, "notice.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); }
        s.Until(() => closed);
    }
}
