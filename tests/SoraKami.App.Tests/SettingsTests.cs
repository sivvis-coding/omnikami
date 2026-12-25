using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

public class SettingsTests
{
    private static string? On(Stage s) => (s.Focused as Button)?.Content as string ?? s.Focused?.Name;

    [AvaloniaFact]
    public void They_are_reached_with_the_gamepad_and_left_with_B()
    {
        using var s = new Stage().Show();
        Assert.IsType<GameTile>(s.Focused!.DataContext); // what they come for is the games
        s.Shot("library");
        s.Press(Pad.Up);
        Assert.Equal("ToSettings", On(s));
        s.Press(Pad.A);
        Assert.Equal((s.Main.Settings, "Arrancar con Windows: no"), (s.Main.Screen, On(s)));
        s.Shot("settings");
        s.Press(Pad.B);
        Assert.Equal((s.Main.Library, "ToSettings"), (s.Main.Screen, On(s)));
        s.Press(Pad.Down);
        Assert.IsType<GameTile>(s.Focused!.DataContext);
    }

    [AvaloniaFact]
    public void They_are_reached_from_any_game_of_the_first_row()
    {
        using var s = new Stage().Show();
        s.Press(Pad.Right, Pad.Up);
        Assert.Equal("ToSettings", On(s));
    }

    [AvaloniaFact]
    public void Without_games_they_are_all_there_is()
    {
        using var s = new Stage();
        s.Handheld.Library.Clear();
        using var hub = new GameHub(s.Handheld, []);
        var window = new MainWindow { DataContext = new MainModel(hub, s.Voice, a => a()) };
        window.Show();
        s.Settle();
        Assert.Equal("ToSettings", (window.FocusManager!.GetFocusedElement() as Button)?.Name);
        window.Close();
    }

    [AvaloniaFact]
    public void What_was_noted_is_seen_from_the_list_and_B_goes_back_one_step()
    {
        using var s = new Stage().Show();
        Assert.Equal("", s.Main.Library.Waiting);
        s.Hub.Note("Uno.", []);
        s.Hub.Note("Dos.", []);
        s.Main.ToSettingsCommand.Execute(null);
        s.Press(Pad.B);
        Assert.Equal("2 fallos apuntados", s.Main.Library.Waiting);
        s.Shot("library-noted");
        s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        Assert.Equal("Ver los apuntados: 2", s.Main.Settings.ReportsText);
        s.Shot("settings-noted");
        s.Main.Settings.OpenReportsCommand.Execute(null);
        s.Press(Pad.B);
        Assert.Same(s.Main.Settings, s.Main.Screen);
        s.Press(Pad.B);
        Assert.Same(s.Main.Library, s.Main.Screen);
    }

    [AvaloniaFact]
    public void B_closes_the_list_of_programs_first()
    {
        using var s = new Stage().Show();
        s.Handheld.Running.Add(new(50, "/games/Other Game/other.exe", 9, true, true));
        s.Main.ToSettingsCommand.Execute(null);
        s.Main.Settings.ChooseCommand.Execute(null);
        s.Settle();
        s.Shot("settings-programs");
        s.Press(Pad.B);
        Assert.Equal((s.Main.Settings, false), (s.Main.Screen, s.Main.Settings.Choosing));
        s.Press(Pad.B);
        Assert.Same(s.Main.Library, s.Main.Screen);
    }

    [AvaloniaFact]
    public void Game_Bar_can_open_the_panel_only_if_the_player_wants()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        Assert.Equal("Abrirme desde Game Bar: no", settings.GameBarText);
        settings.ToggleGameBarCommand.Execute(null);
        Assert.Equal((true, "Abrirme desde Game Bar: sí"), (s.Handheld.OpensFromGameBar, settings.GameBarText));
        settings.ToggleGameBarCommand.Execute(null);
        Assert.Equal((false, "Abrirme desde Game Bar: no"), (s.Handheld.OpensFromGameBar, settings.GameBarText));
    }

    [AvaloniaFact]
    public void From_Game_Bar_the_panel_always_comes_and_does_not_listen()
    {
        using var s = new Stage();
        s.StartGame("Full");
        s.ShowWidget();
        var widget = (WidgetWindow)s.Window!;
        s.Toggle();
        Assert.False(widget.IsVisible);
        int asked = 0;
        nint Game() { asked++; return 5; }
        widget.Bring(Game);
        s.Settle();
        widget.Bring(Game); // it opens, and never puts it away
        s.Settle();
        Assert.Equal((true, false), (widget.IsVisible, s.Widget.Hearing));
        s.GivenBack.Clear();
        s.Press(Pad.B);
        Assert.Equal((false, true, (nint)5), (widget.IsVisible, asked > 0, Assert.Single(s.GivenBack))); // the game, and not Game Bar
        asked = 0;
        widget.Toggle();
        widget.Leave();
        Assert.Equal((0, (nint)1), (asked, s.GivenBack[^1])); // that time it was the one in front
    }

    [AvaloniaFact]
    public void From_Game_Bar_it_is_the_game_that_is_looked_at_to_tell_whether_it_has_put_itself_away()
    {
        using var s = new Stage { Exclusive = true };
        s.StartGame("Full");
        s.ShowWidget();
        var widget = (WidgetWindow)s.Window!;
        s.Toggle();
        s.Game5 = true; // only that window puts itself away, and Game Bar is the one in front
        widget.Bring(() => 5);
        s.Until(() => s.Widget.Toast.Length > 0);
        Assert.StartsWith("El juego se ha minimizado", s.Widget.Toast);
    }
}
