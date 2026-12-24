using Avalonia.Headless.XUnit;
using OmniKami.Windows;

namespace OmniKami.App.Tests;

public class StartTests
{
    [AvaloniaFact]
    public async Task It_says_how_far_Windows_lets_it_start_by_itself()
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

        s.Handheld.Allows = Startup.Desktop;
        await library.ToggleStartCommand.ExecuteAsync(null);
        Assert.Equal("Arrancar con Windows: solo en el escritorio", library.StartText);
        Assert.StartsWith("Windows no ha dado permiso", library.Problems);
        await library.ToggleStartCommand.ExecuteAsync(null);
        Assert.False(library.Starts);
        Assert.Equal("", library.Problems);
    }

    [AvaloniaFact]
    public async Task It_does_not_say_that_it_is_off_when_Windows_keeps_it_on()
    {
        using var s = new Stage().Show();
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
        Assert.Equal("Windows ha abierto OmniKami a las 09:05.", s.Main.Library.AloneText);
        s.Handheld.InXboxMode = true;
        s.Main.Library.OpenedAlone(new(2026, 12, 24, 19, 2, 0));
        Assert.Equal("Windows ha abierto OmniKami a las 19:02, en el modo Xbox.", s.Main.Library.AloneText);
        s.Settle();
        s.Shot("alone");
    }
}
