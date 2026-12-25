using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Games;
using SoraKami.Performance;
using SoraKami.Trophies;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

public class ScreenTests
{
    [AvaloniaFact]
    public void From_the_library_to_40_FPS_with_only_the_gamepad()
    {
        using var s = new Stage().Show();
        Assert.IsType<Button>(s.Focused);
        s.Shot("1-library");
        s.Press(Pad.A);
        Assert.Equal("Full", s.Game.Name);
        s.Game.Performance.PickCommand.Execute("60");
        Focus(s, "30");
        s.Press(Pad.Right, Pad.A);
        Assert.True(s.Game.Performance.Is40);
        Assert.Equal(40, s.Hub.Saved("full").Plan.Target);
        s.Shot("2-performance");
        s.Press(Pad.B, Pad.Right, Pad.A);
        Assert.Equal("Plain", s.Game.Name);
        s.Press(Pad.B, Pad.A);
        Assert.Equal("Plain", s.Game.Name); // back to where you were
    }

    [AvaloniaTheory]
    [InlineData(0), InlineData(1), InlineData(2)]
    public void Every_button_can_be_reached_with_the_directional_pad(int tab)
    {
        using var s = new Stage();
        s.Handheld.Allowed = Permission.Missing;
        s.Download("better-1.zip", "better.dll");
        s.Download("other.zip", "b.txt");
        s.Show();
        s.Press(Pad.A);
        s.Game.Performance.FeelCommand.Execute("Blurry");
        s.Game.Tab = tab;
        s.Settle();

        WalkEverywhere(s, () => { if (tab == 2) s.Game.Trophies.Selected = s.Game.Trophies.Rows[0]; }); // moving along the list changes the other half
    }

    private static void WalkEverywhere(Stage s, Action reset)
    {
        var all = Reachable(s);
        Assert.True(all.Count > 5);
        var seen = new HashSet<InputElement>();
        var todo = new Stack<InputElement>([s.Focused!]);
        while (todo.TryPop(out var at))
        {
            if (!seen.Add(at)) continue;
            foreach (var way in new[] { Pad.Up, Pad.Down, Pad.Left, Pad.Right })
            {
                reset();
                s.Settle();
                at.Focus();
                s.Press(way);
                if (s.Focused is { } next) { InSight(next); todo.Push(next); }
            }
        }
        Assert.Empty(all.Where(b => !seen.Contains(b)).Select(Name));
    }

    private static void InSight(InputElement e)
    {
        if (e.FindAncestorOfType<ScrollViewer>() is not { } scroll || e.Bounds.Height + 8 > scroll.Viewport.Height) return;
        double top = e.TranslatePoint(default, scroll)!.Value.Y;
        Assert.True(top >= 0 && top + e.Bounds.Height <= scroll.Viewport.Height + .5, $"{Name(e)} is cut: at {top:0} of {scroll.Viewport.Height:0}");
    }

    [AvaloniaFact]
    public void It_opens_as_a_window_that_fits_and_follows_the_colours_of_Windows()
    {
        using var s = new Stage().Show();
        Assert.Equal(WindowState.Normal, s.Window!.WindowState);
        Assert.InRange(s.Window.Width, 800, 1100);
        Assert.InRange(s.Window.Height, 430, 632); // what the console leaves with its taskbar and the title bar
        Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant);
    }

    [AvaloniaFact]
    public void The_shoulder_buttons_change_tab_and_go_round()
    {
        using var s = new Stage().Show();
        s.Press(Pad.A, Pad.RB);
        Assert.Equal(1, s.Game.Tab);
        s.Press(Pad.LB, Pad.LB);
        Assert.Equal(2, s.Game.Tab);
        s.Press(Pad.RB);
        Assert.Equal(0, s.Game.Tab);
    }

    [AvaloniaFact]
    public void Opening_a_game_goes_to_it_and_shows_how_it_runs()
    {
        using var s = new Stage().Show();
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(60));
        s.StartGame("Full");
        Assert.Equal("Full", s.Game.Name);
        Assert.Equal("Midiendo…", s.Game.Performance.Headline);
        foreach (var f in s.Handheld.Play(22)) s.Hub.Session!.Add(f);
        s.Settle();
        Assert.Equal("Ajustado a 40", s.Game.Performance.Headline);
        Assert.Equal("límite 40", s.Game.Performance.CapText);
        foreach (var f in s.Handheld.Play(6)) s.Hub.Session!.Add(f);
        s.Settle();
        Assert.Equal("No aguanta 60 FPS, así que lo mantengo en 40. Lo que frena es la gráfica: bajar resolución o calidad sí ayuda.", s.Game.Performance.Detail);
        s.Shot("3-playing");
        foreach (var f in s.Handheld.Play(150)) s.Hub.Session!.Add(f);
        s.CloseGame();
        Assert.Equal("Última partida", s.Game.Performance.Headline);
        Assert.StartsWith("4", s.Game.Performance.Fps);
        s.Shot("7-after");
        Assert.False(s.Handheld.Amd.State.Cap!.Value.On);
    }

    [AvaloniaTheory]
    [InlineData(38.6, "Va fino", Limit.Cap)] [InlineData(37.8, "No llega a 40", Limit.Gpu)]
    public void What_it_says_of_the_FPS_does_not_contradict_itself(double fps, string headline, Limit stops)
    {
        using var s = new Stage().Show();
        s.Handheld.Capable = fps;
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(40));
        s.StartGame("Full");
        foreach (var f in s.Handheld.Play(6)) s.Hub.Session!.Add(f);
        s.Settle();
        Assert.Equal((headline, Diagnosis.WhatLimits(FrameStats.Empty with { Limit = stops, AvgFps = fps }, 40)), (s.Game.Performance.Headline, s.Game.Performance.Detail));
    }

    [AvaloniaTheory, InlineData(true), InlineData(false)]
    public void A_limit_of_another_program_is_not_taken_for_what_the_player_chose(bool inThePanel)
    {
        using var s = new Stage();
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(40));
        if (!inThePanel) s.Show();
        s.StartGame("Full");
        if (inThePanel) s.ShowWidget();
        var fps = inThePanel ? s.Widget.Game!.Performance : s.Game.Performance;
        Play(11);
        Assert.Equal(("Va fino", true, false), (fps.Headline, fps.Is40, fps.CanPutBack));

        s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 1000) };
        Play(6);
        Assert.Equal(("Tu límite de 40 no está puesto", "sin límite", Mood.Startled), (fps.Headline, fps.CapText, fps.Mood));
        Assert.Equal((false, false, true), (fps.Is40, fps.IsFree, fps.CanPutBack));
        Assert.EndsWith("pulsa «Volver a ponerlo» en la pestaña de los FPS.", fps.Detail);
        Assert.Equal(40, fps.Wanted); // that is still what they want
        s.Shot(inThePanel ? "lost-limit-panel" : "lost-limit");

        var button = s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Volver a ponerlo" && b.IsEffectivelyVisible);
        button.Focus();
        s.Press(Pad.A);
        Assert.Equal((new Setting(true, 40), true, false), (s.Handheld.Amd.State.Cap!.Value, fps.Is40, fps.CanPutBack));
        Play(6);
        Assert.Equal(("Va fino", "límite 40"), (fps.Headline, fps.CapText));

        void Play(double seconds) { foreach (var f in s.Handheld.Play(seconds)) s.Hub.Session!.Add(f); s.Settle(); }
    }

    [AvaloniaTheory]
    [InlineData(60, false, "No llega a su límite", "límite 60")] [InlineData(1000, false, "Sin límite", "sin límite")] [InlineData(1000, true, "Sin límite", "sin límite")]
    public void What_nobody_asked_for_here_is_never_a_goal(int cap, bool free, string headline, string text)
    {
        using var s = new Stage().Show();
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, cap) };
        if (free) s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(null, Free: true));
        s.StartGame("Full");
        foreach (var f in s.Handheld.Play(6)) s.Hub.Session!.Add(f);
        s.Settle();
        var fps = s.Game.Performance;
        Assert.Equal((headline, text, cap == 1000, false), (fps.Headline, fps.CapText, fps.IsFree, fps.CanPutBack));
        Assert.Equal(cap == 60, fps.Detail.StartsWith("Ya tenías puesto un límite"));
    }

    [AvaloniaFact]
    public void A_symptom_brings_advice_that_can_be_applied_and_undone()
    {
        using var s = new Stage().Show();
        var original = File.ReadAllText(s.SettingsPath);
        s.Press(Pad.A);
        s.Game.Performance.FeelCommand.Execute("Blurry");
        s.Settle();
        s.Shot("4-advice");
        var card = s.Game.Performance.Advice.First(a => a.Advice.Set is not null);
        Assert.Equal("Sube la resolución mínima", card.Title);
        card.ActCommand.Execute(null);
        Assert.Contains("Scale=67", File.ReadAllText(s.SettingsPath));
        Assert.DoesNotContain(s.Game.Performance.Advice, a => a.Title == card.Title);

        var driver = s.Game.Performance.Advice.First(a => a.Advice.Driver is not null);
        driver.ActCommand.Execute(null);
        Assert.NotNull(s.Hub.Saved("full").Plan.Driver);

        Assert.True(s.Game.Performance.CanUndo);
        s.Game.Performance.UndoCommand.Execute(null);
        Assert.Equal(original, File.ReadAllText(s.SettingsPath));
        Assert.Null(s.Hub.Saved("full").Plan.Driver);
        Assert.False(s.Game.Performance.CanUndo);
    }

    private static readonly GameFolder Screened = new("full", file => file != "game.json" ? null : """
        {"id":"full","name":"Full","steamAppId":1,"exe":"Full.exe","antiCheat":"none",
         "settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{
            "displayMode":{"key":"Video/Mode","values":["0","1"],"on":"1","off":"0"},"frameCap":{"key":"Video/Cap","values":["30","60","120"]},
            "shadows":{"key":"Video/Shadows","values":["LOW","HIGH"]}}},
         "recipes":{"stutter":[{"title":"Baja las sombras","why":"Pesan mucho.","set":{"shadows":"LOW"},"source":"https://example.com"}]}}
        """);

    [AvaloniaFact]
    public void All_that_is_recommended_goes_with_one_button_the_graphics_and_the_screen()
    {
        using var s = new Stage([Screened]);
        const string Before = "[Video]\nMode=0\nCap=120\nShadows=HIGH\n";
        File.WriteAllText(s.SettingsPath, Before);
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(60));
        s.Show().Press(Pad.A);
        s.Game.Performance.FeelCommand.Execute("Stutter");
        s.Settle();
        Assert.Equal(["Límite del propio juego: 120 → 60", "Sombras: alto → bajo", "Modo de pantalla: pantalla completa exclusiva → sin bordes"], s.Game.Performance.AllText.Split('\n'));
        s.Shot("all");
        s.Game.Performance.ApplyAllCommand.Execute(null);
        s.Hub.Tick();
        s.Settle();
        Assert.Equal("[Video]\nMode=1\nCap=60\nShadows=LOW\n", File.ReadAllText(s.SettingsPath));
        Assert.Equal(("", true), (s.Game.Performance.AllText, s.Game.Performance.CanUndo));
        s.Game.Performance.UndoCommand.Execute(null);
        s.Hub.Tick();
        Assert.Equal(Before, File.ReadAllText(s.SettingsPath));
    }

    [AvaloniaFact]
    public void From_the_panel_the_graphics_wait_until_the_game_is_closed()
    {
        using var s = new Stage([Screened]);
        const string Before = "[Video]\nMode=0\nCap=60\nShadows=HIGH\n";
        File.WriteAllText(s.SettingsPath, Before);
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(60));
        s.StartGame("Full");
        s.ShowWidget();
        while (!s.Widget.OnPerformance) s.Press(Pad.RB);
        var tab = s.Widget.Game!.Performance;
        Assert.Equal("Modo de pantalla: pantalla completa exclusiva → sin bordes", tab.AllText); // one alone has no button there
        s.Shot("all-panel");
        tab.ApplyAllCommand.Execute(null);
        s.Hub.Tick();
        Assert.Equal((Before, ""), (File.ReadAllText(s.SettingsPath), tab.AllText));
        s.CloseGame();
        s.Hub.Tick();
        Assert.Contains("Mode=1", File.ReadAllText(s.SettingsPath));
    }

    private static readonly GameFolder Pretty = new("full", file => file != "game.json" ? null : """
        {"id":"full","name":"Full","steamAppId":1,"exe":"Full.exe","antiCheat":"none",
         "settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{
            "displayMode":{"key":"Video/Mode","values":["0","1"],"on":"1","off":"0"},
            "shadows":{"key":"Video/Shadows","values":["Q_LOW","Q_MEDIUM","Q_HIGH","Q_VERY_HIGH"]},
            "textures":{"key":"Video/Textures","values":["LOW","HIGH"]},
            "motionBlur":{"key":"Video/Blur","values":["0","1"],"on":"1","off":"0"},
            "drawDistance":{"key":"Video/Far","min":0,"max":1,"step":0.1}}}}
        """);
    private const string AsItWas = "[Video]\nMode=1\nShadows=Q_MEDIUM\nTextures=LOW\nBlur=1\nFar=0.500000\n";

    [AvaloniaFact]
    public void The_graphics_are_moved_by_hand_with_the_gamepad()
    {
        using var s = new Stage([Pretty]);
        File.WriteAllText(s.SettingsPath, AsItWas);
        s.Show().Press(Pad.A);
        var tab = s.Game.Performance;
        Assert.Equal((true, false), (tab.HasKnobs, tab.Adjusting));
        tab.AdjustCommand.Execute(null);
        s.Settle();
        Assert.Equal(["Modo de pantalla: sin bordes", "Sombras: medio", "Texturas: bajo", "Distancia de dibujado: 0,5", "Desenfoque de movimiento: sí"], tab.Knobs.Select(k => $"{k.Name}: {k.Now}"));
        s.Shot("graphics");
        var shadows = tab.Knobs[1];
        var more = s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Command == shadows.MoreCommand);
        more.Focus();
        for (int i = 0; i < 3; i++) s.Press(Pad.A); // one more than there are
        Assert.Equal(("muy alto", more), (shadows.Now, s.Focused));
        tab.Knobs[3].LessCommand.Execute(null);
        tab.Knobs[4].LessCommand.Execute(null);
        s.Hub.Tick();
        Assert.Equal("[Video]\nMode=1\nShadows=Q_VERY_HIGH\nTextures=LOW\nBlur=0\nFar=0.4\n", File.ReadAllText(s.SettingsPath));
        tab.UndoCommand.Execute(null);
        s.Hub.Tick();
        Assert.Equal(AsItWas, File.ReadAllText(s.SettingsPath));
    }

    [AvaloniaFact]
    public void With_two_buttons_everything_is_set_and_nothing_else_is_in_sight()
    {
        using var s = new Stage([Pretty]);
        s.Hub.MoreOptions = false;
        File.WriteAllText(s.SettingsPath, AsItWas);
        s.Show().Press(Pad.A);
        var tab = s.Game.Performance;
        string[] InSight() => [.. s.Window!.GetVisualDescendants().OfType<PerformanceView>().Single().GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.TemplatedParent is null).Select(b => Avalonia.Automation.AutomationProperties.GetName(b) ?? $"{b.Content}")];
        Assert.Equal(["Rendimiento", "Calidad", "Más opciones"], InSight());
        s.Shot("modes");

        s.Press(Pad.Right, Pad.A); // the first one is where the gamepad is
        s.Hub.Tick();
        Assert.Equal((false, true, 60), (tab.IsPerformance, tab.IsQuality, s.Hub.Games[0] is var g ? s.Hub.PlanOf(g).Target : 0));
        Assert.Equal("[Video]\nMode=1\nShadows=Q_HIGH\nTextures=HIGH\nBlur=1\nFar=0.500000\n", File.ReadAllText(s.SettingsPath));

        tab.PlayCommand.Execute("Performance");
        s.Hub.Tick();
        s.Settle();
        s.Shot("modes-performance");
        Assert.Equal((true, false, 120), (tab.IsPerformance, tab.IsQuality, s.Hub.PlanOf(s.Hub.Games[0]).Target));
        Assert.Contains("Shadows=Q_MEDIUM\nTextures=LOW", File.ReadAllText(s.SettingsPath));
        Assert.Equal(["Rendimiento", "Calidad", "Más opciones", "Deshacer todo"], InSight());

        tab.PickCommand.Execute("40"); // by hand, so it is none of them any more
        Assert.Equal((false, false), (tab.IsPerformance, tab.IsQuality));
        tab.UndoCommand.Execute(null);
        s.Hub.Tick();
        Assert.Equal(AsItWas, File.ReadAllText(s.SettingsPath));
    }

    [AvaloniaTheory]
    [InlineData(PlayMode.Quality, 60, "Va a 60 FPS también en Calidad.")]
    [InlineData(PlayMode.Quality, 40, "En Calidad va a 40 FPS.")]
    [InlineData(PlayMode.Quality, 22, "En Calidad se queda en 22 FPS. Le va mejor Rendimiento.")]
    [InlineData(PlayMode.Performance, 120, "Va a 120 FPS.")]
    [InlineData(PlayMode.Performance, 90, "Va a 90 FPS.")]
    [InlineData(PlayMode.Performance, 30, "Va a 30 FPS. Pulsa Rendimiento otra vez y le saco más.")]
    public void After_playing_it_says_how_far_the_mode_gets_in_that_game(PlayMode mode, double fps, string text)
    {
        using var s = new Stage([Pretty]);
        File.WriteAllText(s.SettingsPath, AsItWas.Replace("LOW", "HIGH"));
        s.Show().Press(Pad.A);
        var tab = s.Game.Performance;
        tab.PlayCommand.Execute($"{mode}");
        s.Hub.Tick();
        Assert.Equal("Listo. Juega un rato y te digo cómo va.", tab.ModeText);
        void Played() { s.Hub.Log.Add(new("full", DateTimeOffset.Now, 10, 60, 60, FrameStats.Empty with { Frames = 5000, AvgFps = fps, CapableFps = fps }, s.Handheld.Now([], null))); tab.Refresh(); }
        Played();
        Assert.Equal(text, tab.ModeText);
        if (!text.Contains("otra vez")) return;

        tab.PlayCommand.Execute($"{mode}");
        s.Hub.Tick();
        Assert.Contains("Shadows=Q_LOW\nTextures=LOW", File.ReadAllText(s.SettingsPath));
        Assert.Equal("Listo. Juega un rato y te digo cómo va.", tab.ModeText);
        Played();
        Assert.Equal("Este juego da para 30 FPS como mucho.", tab.ModeText);
    }

    [AvaloniaFact]
    public void Of_a_game_whose_graphics_are_not_known_it_says_what_is_left_to_the_player()
    {
        using var s = new Stage().Show();
        s.Press(Pad.Right, Pad.A);
        s.Game.Performance.PlayCommand.Execute("Quality");
        Assert.Equal("No sé cambiar los gráficos de este juego: ponlos en alto en su menú. De los FPS me encargo yo.", s.Game.Performance.ModeText);
    }

    [AvaloniaFact]
    public void In_the_panel_the_FPS_change_at_once_and_the_graphics_when_the_game_is_closed()
    {
        using var s = new Stage([Pretty]);
        File.WriteAllText(s.SettingsPath, AsItWas);
        s.StartGame("Full");
        s.ShowWidget();
        while (!s.Widget.OnPerformance) s.Press(Pad.RB);
        s.Hub.MoreOptions = false;
        var tab = s.Widget.Game!.Performance;
        tab.PlayCommand.Execute("Quality");
        s.Settle();
        s.Shot("modes-panel");
        s.Hub.Tick();
        Assert.Equal((60, "Los FPS, ya. Los gráficos cambian en cuanto cierres el juego.", AsItWas), (s.Hub.Session!.State.Cap, tab.ModeText, File.ReadAllText(s.SettingsPath)));
        s.CloseGame();
        s.Hub.Tick();
        Assert.Contains("Shadows=Q_HIGH", File.ReadAllText(s.SettingsPath));
    }

    [AvaloniaFact]
    public void The_game_is_closed_and_opened_again_if_the_player_says_so()
    {
        using var s = new Stage([Pretty]);
        s.Hub.MoreOptions = false;
        File.WriteAllText(s.SettingsPath, AsItWas);
        s.StartGame("Full");
        s.ShowWidget();
        while (!s.Widget.OnPerformance) s.Press(Pad.RB);
        var tab = s.Widget.Game!.Performance;
        Assert.False(tab.CanRestart); // nothing is waiting for it
        tab.PlayCommand.Execute("Quality");
        s.Settle();
        Button Named(string text) => s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.Content as string == text);
        Named("Reiniciar el juego").Focus();
        s.Press(Pad.A);
        s.Shot("restart");
        Assert.Equal((true, Named("Ahora no")), (tab.AsksRestart, s.Focused)); // pressing twice loses nothing
        s.Press(Pad.A);
        Assert.Equal((true, false, 1), (tab.OffersRestart, s.Hub.Restarting, s.Handheld.Running.Count));

        tab.AskRestartCommand.Execute(null);
        s.Settle();
        Named("Sí, reiniciar").Focus();
        s.Press(Pad.A);
        s.Hub.Tick(); // it is seen closed
        s.Settle();
        Assert.False(s.Window!.IsVisible);
        s.Hub.Tick();
        Assert.Contains("Shadows=Q_HIGH", File.ReadAllText(s.SettingsPath));
        Assert.Empty(s.Handheld.Opened); // not so soon, or Steam would not do it
        for (int i = 0; i < 5; i++) s.Hub.Tick();
        Assert.Equal(["steam 1"], s.Handheld.Opened); // and only once
        Assert.False(s.Hub.Restarting);
    }

    [AvaloniaFact]
    public void The_watts_that_are_not_needed_are_taken_away_with_one_button()
    {
        using var s = new Stage([Pretty]);
        s.Hub.MoreOptions = false;
        s.StartGame("Full");
        s.ShowWidget();
        while (!s.Widget.OnPerformance) s.Press(Pad.RB);
        var tab = s.Widget.Game!.Performance;
        tab.PlayCommand.Execute("Quality");
        Assert.False(tab.CanSave); // not in this machine
        s.Handheld.WithWatts();
        s.CloseGame();
        s.StartGame("Full");
        tab = s.Widget.Game!.Performance;
        Assert.True(tab.CanSave);
        tab.ToggleSavingCommand.Execute(null);
        Assert.Equal((true, true), (tab.Saving, tab.IsQuality)); // it is still the same mode
        (s.Handheld.Capable, s.Handheld.Asus.Needs) = (100, 14);
        foreach (var frame in s.Handheld.Play(300)) s.Hub.Session!.Add(frame);
        s.Settle();
        s.Shot("watts");
        Assert.Equal((14, "Te basta con 14 W para ir a 60 FPS."), (s.Handheld.Asus.Watts, tab.WattsText));
        Assert.Contains(Facts.Now(s.Hub), f => f == "Vatios: 14, los justos. Los del modo de Armoury Crate: 17");
        s.Handheld.Running.Add(new(99, Path.Combine(s.Root, "browser.exe"), 1, true, true));
        s.Hub.Tick();
        s.Hub.Tick();
        Assert.Equal(17, s.Handheld.Asus.Watts); // the browser has them all
        s.Handheld.Running.RemoveAt(1);
        s.Hub.Tick();
        Assert.Equal(14, s.Handheld.Asus.Watts);
        s.CloseGame();
        Assert.Equal((17, new Enough(60, 14)), (s.Handheld.Asus.Watts, s.Hub.Saved("full").Enough));
        Assert.Equal("La última vez bastaron 14 W para ir a 60 FPS.", new PerformanceModel(s.Hub, s.Hub.Games[0], _ => { }, () => { }).WattsText);
    }

    private static void Plug(Stage s, bool battery)
    {
        s.Handheld.OnBattery = battery;
        s.Hub.Tick();
        s.Hub.Tick();
        s.Settle();
    }

    [AvaloniaFact]
    public void With_the_battery_each_game_has_its_own_limit_and_watts()
    {
        using var s = new Stage([Pretty]);
        s.Hub.MoreOptions = false;
        s.Handheld.WithWatts();
        s.StartGame("Full");
        s.ShowWidget();
        while (!s.Widget.OnPerformance) s.Press(Pad.RB);
        var tab = s.Widget.Game!.Performance;
        tab.PlayCommand.Execute("Quality");
        List<string> told = [];
        s.Hub.Message += told.Add;
        Plug(s, battery: true);
        Assert.Equal((60, true, null), (s.Hub.Session!.State.Cap, tab.IsQuality, tab.OtherText)); // nothing has been chosen here, so it is the same
        Assert.Empty(told);
        tab.PickCommand.Execute("40");
        tab.ToggleSavingCommand.Execute(null);
        Assert.Equal("Esto es con batería. Con el cargador: 60 FPS.", tab.OtherText);
        (s.Handheld.Capable, s.Handheld.Asus.Needs) = (80, 12);
        foreach (var frame in s.Handheld.Play(300)) s.Hub.Session!.Add(frame);
        s.Settle();
        s.Shot("battery");
        Assert.Equal(12, s.Handheld.Asus.Watts);

        s.Handheld.OnBattery = false; // it comes and goes while the plug goes in
        s.Hub.Tick();
        s.Handheld.OnBattery = true;
        s.Hub.Tick();
        Assert.Equal(40, s.Hub.Session!.State.Cap);
        Plug(s, battery: false);
        Assert.Equal((60, 17, true, false), (s.Hub.Session!.State.Cap, s.Handheld.Asus.Watts, tab.IsQuality, tab.Saving));
        Assert.Equal("Esto es con el cargador. Con batería: 40 FPS, ahorrando vatios.", tab.OtherText);
        Assert.Equal("Ahora con el cargador: 60 FPS.", Assert.Single(told));
        s.CloseGame();

        // Also with the game closed, and in another SoraKami.
        s.Handheld.OnBattery = true;
        using var again = new GameHub(s.Handheld, []);
        Assert.Equal((40, true, new Enough(40, 12)), (again.Saved("full").Plan.Target, again.Saved("full").Plan.Saving, again.Saved("full").Enough));
    }

    [AvaloniaFact]
    public void A_mode_is_for_the_battery_and_the_charger_and_undoing_too()
    {
        using var s = new Stage([Pretty]);
        s.Hub.MoreOptions = false;
        s.Handheld.WithWatts();
        s.StartGame("Full");
        s.ShowWidget();
        while (!s.Widget.OnPerformance) s.Press(Pad.RB);
        var tab = s.Widget.Game!.Performance;
        Plug(s, battery: true);
        tab.PickCommand.Execute("40");
        Plug(s, battery: false);
        Assert.Equal((40, null), (tab.Wanted ?? s.Hub.Saved("full").Plan.Target, tab.OtherText)); // the only one chosen is for both
        tab.PickCommand.Execute("60");
        tab.ToggleSavingCommand.Execute(null);
        Assert.Equal("Esto es con el cargador. Con batería: 40 FPS.", tab.OtherText);

        Plug(s, battery: true);
        tab.PlayCommand.Execute("Quality"); // the graphics are the same in both
        Plug(s, battery: false);
        Assert.Equal((60, true, true), (s.Hub.Saved("full").Plan.Target, tab.Saving, tab.IsQuality));

        Plug(s, battery: true);
        Assert.True(tab.CanUndo);
        tab.UndoCommand.Execute(null);
        Plug(s, battery: false);
        Assert.Equal((false, false), (tab.Saving, tab.IsQuality));
    }

    [AvaloniaFact]
    public void A_game_that_does_not_let_itself_be_closed_is_never_forced()
    {
        using var s = new Stage([Pretty]);
        File.WriteAllText(s.SettingsPath, AsItWas);
        s.Handheld.Closes = _ => false;
        s.StartGame("Full");
        var game = s.Hub.Active!;
        Assert.StartsWith("El juego no se deja cerrar", s.Hub.Restart(game));
        for (int i = 0; i < 5; i++) s.Hub.Tick();
        Assert.Equal((game, 0), (s.Hub.Active, s.Handheld.Opened.Count));
        s.CloseGame(); // the player does it
        for (int i = 0; i < 5; i++) s.Hub.Tick();
        Assert.Equal(["steam 1"], s.Handheld.Opened);
        Assert.Equal("El juego ya está cerrado.", s.Hub.Restart(game));
    }

    [AvaloniaFact]
    public void The_panel_too_says_that_the_game_does_not_close()
    {
        using var s = new Stage([Pretty]);
        s.Handheld.Closes = _ => true; // it has been asked to, and asks the player whether to save
        s.StartGame("Full");
        s.ShowWidget();
        s.Hub.Tell("Otra cosa.");
        s.Settle();
        Assert.Equal("", s.Widget.Toast);
        s.Hub.Restart(s.Hub.Active!);
        s.Hub.Tell("No se deja.");
        s.Settle();
        Assert.Equal("No se deja.", s.Widget.Toast);
    }

    [AvaloniaFact]
    public void Without_knowing_its_graphics_there_is_nothing_to_move()
    {
        using var s = new Stage().Show();
        s.Press(Pad.Right, Pad.A);
        Assert.False(s.Game.Performance.HasKnobs);
    }

    [AvaloniaFact]
    public void What_the_game_is_going_to_do_by_itself_the_driver_stops_doing_with_the_same_button()
    {
        using var s = new Stage([new("full", file => file != "game.json" ? null : """
            {"id":"full","name":"Full","steamAppId":1,"exe":"Full.exe","antiCheat":"none",
             "settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{"upscaler":{"key":"Video/Scaler","values":["OFF","FSR"],"off":"OFF"}}},
             "recipes":{"blurry":[{"title":"Pon FSR","why":"Escala mejor.","set":{"upscaler":"FSR"},"source":"https://example.com"}]}}
            """)]);
        File.WriteAllText(s.SettingsPath, "[Video]\nScaler=OFF\n");
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(60, Driver: new(Rsr: new(true, 80))));
        s.Show().Press(Pad.A);
        s.Game.Performance.FeelCommand.Execute("Blurry");
        var card = s.Game.Performance.Advice.First(a => a.Title == "Pon FSR");
        Assert.Equal((false, true), (card.InGame, card.NeedsClosedGame));
        card.ActCommand.Execute(null);
        Assert.Contains("Scaler=FSR", File.ReadAllText(s.SettingsPath));
        Assert.False(s.Hub.Saved("full").Plan.Driver!.Rsr!.Value.On);
    }

    [AvaloniaFact]
    public async Task A_downloaded_mod_is_found_installed_and_removed()
    {
        using var s = new Stage().Show();
        s.Press(Pad.A, Pad.RB);
        var card = s.Game.Mods.Recommended.Single();
        Assert.True(card.CanOpen && !card.CanInstall);
        card.OpenCommand.Execute(null);
        Assert.Equal(["https://example.com/better"], s.Handheld.Opened);

        s.Download("better-1.zip", "better.dll", "setup.exe");
        s.Game.Mods.RefreshCommand.Execute(null);
        s.Settle();
        card = s.Game.Mods.Recommended.Single();
        s.Shot("5-mods");
        await card.InstallCommand.ExecuteAsync(null);
        var file = Path.Combine(s.GameFolder, "bin", "better.dll");
        Assert.True(File.Exists(file));
        Assert.False(File.Exists(Path.Combine(s.GameFolder, "bin", "setup.exe")));
        Assert.Equal("Better instalado. No he copiado setup.exe: no pongo programas ni ajustes del motor.", s.Main.Toast);
        Assert.Empty(Directory.GetDirectories(Path.Combine(s.Handheld.DataFolder, "unpack")));

        await s.Game.Mods.Recommended.Single().RemoveCommand.ExecuteAsync(null);
        Assert.False(File.Exists(file));
    }

    [AvaloniaFact]
    public async Task A_mod_put_by_hand_counts_and_comes_back_after_another()
    {
        using var s = new Stage();
        File.WriteAllText(Path.Combine(s.GameFolder, "bin", "better.dll"), "mine");
        File.WriteAllText(Path.Combine(s.GameFolder, "bin", "dxgi.dll"), "mine");
        s.Show();
        s.Press(Pad.A);
        s.Game.Performance.FeelCommand.Execute("Blurry");
        Assert.DoesNotContain(s.Game.Performance.Advice, a => a.Advice.ModId is not null); // it is already there
        s.Press(Pad.RB);
        var (card, other) = (s.Game.Mods.Recommended.Single(), s.Game.Mods.Others.Single());
        Assert.Equal(("Puesto a mano.", true, false, false, false), (card.State, card.CanRemove, card.CanInstall, card.CanOpen, card.CanGiveBack));
        Assert.Equal(("dxgi.dll", "1 fichero, junto al programa del juego", "Puesto a mano.", true), (other.Name, other.What, other.State, other.CanRemove));
        s.Shot("11-mods-by-hand");

        s.Download("better-1.zip", "better.dll");
        await s.Game.Mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Puesto a mano. Si instalas el que has descargado (better-1.zip), al quitarlo volverá este.", s.Game.Mods.Recommended.Single().State);
        await s.Game.Mods.Recommended.Single().InstallCommand.ExecuteAsync(null);
        await s.Game.Mods.Recommended.Single().RemoveCommand.ExecuteAsync(null);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(s.GameFolder, "bin", "better.dll")));
    }

    private static byte[] Png(int width, int height)
    {
        using var draw = new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(width, height), new Vector(96, 96));
        using var file = new MemoryStream();
        draw.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        return file.ToArray();
    }

    [AvaloniaTheory]
    [InlineData("damaged")]
    [InlineData("huge")]
    [InlineData("tall")]
    [InlineData("none")]
    public async Task Games_show_their_picture_or_their_initial(string other)
    {
        using var s = new Stage();
        var (good, bad) = (Png(460, 215), other switch { "damaged" => "damaged"u8.ToArray(), "huge" => Png(9000, 900), "tall" => Png(2, 2000), _ => null });
        int asked = 0;
        s.Handheld.Pictures = id => { Interlocked.Increment(ref asked); return Task.FromResult(id == 1 ? good : bad); };
        s.Show();
        Task<Avalonia.Media.Imaging.Bitmap?> Picture(string name) => s.Main.Library.Games.Single(g => g.Name == name).Picture;
        var picture = await Picture("Full");
        Assert.NotNull(picture);
        Assert.Null(await Picture("Plain"));
        s.Settle();
        Assert.Contains(s.Window!.GetVisualDescendants().OfType<Image>(), i => i.Source == picture);
        s.StartGame("Plain"); // makes the tiles again
        s.Press(Pad.B);
        s.Settle();
        Assert.Null(await Picture("Plain"));
        Assert.Same(picture, await Picture("Full"));
        Assert.Equal(2, asked); // the one that failed is not asked for each time the list is seen
    }

    [AvaloniaFact]
    public async Task Mods_wait_for_the_game_to_close_and_unknown_ones_ask_twice()
    {
        using var s = new Stage().Show();
        s.Download("mystery.zip", "x.asi");
        s.Press(Pad.A, Pad.RB);
        await s.Game.Mods.MoreCommand.ExecuteAsync(null);
        s.Handheld.Running.Add(new(9, Path.Combine(s.GameFolder, "bin", "Full.exe"), 1, true, true)); // not noticed yet by the hub
        var card = s.Game.Mods.Others.Single();
        await card.InstallCommand.ExecuteAsync(null);
        Assert.Contains("Cierra el juego", s.Main.Toast);
        s.Handheld.Running.Clear();
        await card.InstallCommand.ExecuteAsync(null);
        Assert.Contains("¿Seguro", s.Main.Toast);
        Assert.Equal("Sí, instalar", card.InstallText);
        Assert.False(File.Exists(Path.Combine(s.GameFolder, "bin", "x.asi")));

        // There is one more reason now, so it asks again before a second press can hide it.
        File.WriteAllText(Path.Combine(s.GameFolder, "bin", "dxgi.dll"), "mine");
        File.Delete(Path.Combine(s.Handheld.Downloads, "mystery.zip"));
        s.Download("mystery.zip", "x.asi", "dxgi.dll");
        await card.InstallCommand.ExecuteAsync(null);
        Assert.Contains("¿Seguro", s.Main.Toast);
        Assert.Contains("dxgi.dll", s.Main.Toast);

        // And whoever comes back later has forgotten the question.
        await s.Game.Mods.RefreshCommand.ExecuteAsync(null);
        card = s.Game.Mods.Others.Single(c => c.CanInstall);
        Assert.Equal("mystery", card.Name);
        await card.InstallCommand.ExecuteAsync(null);
        Assert.False(File.Exists(Path.Combine(s.GameFolder, "bin", "x.asi")));
        await card.InstallCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(s.GameFolder, "bin", "x.asi")));
    }

    [AvaloniaFact]
    public void Pressing_twice_never_falls_on_another_button()
    {
        using var s = new Stage();
        s.Download("better-1.zip", "better.dll");
        s.Show();
        s.Press(Pad.A, Pad.RB);
        Focus(s, "Instalar");
        s.Window!.Press(Pad.A); // it looks inside the archive, away from the screen
        s.Window.Press(Pad.A);
        Assert.Equal("Instalar", Assert.IsType<Button>(s.Focused).Content);
        Assert.Empty(s.Handheld.Opened);
        for (int i = 0; i < 200 && s.Game.Mods.Busy; i++) { Thread.Sleep(5); s.Settle(); }
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public async Task A_mod_goes_out_of_the_game_that_it_is_in(bool demo)
    {
        using var s = new Stage();
        s.StartGame("Full");
        s.CloseGame();
        s.Download("better-1.zip", "better.dll");
        s.Show();
        s.Press(Pad.A, Pad.RB);
        var file = Path.Combine(s.GameFolder, "bin", "better.dll");
        await s.Game.Mods.Recommended.Single().InstallCommand.ExecuteAsync(null);
        Assert.True(File.Exists(file));
        s.Window!.Close();
        if (demo) // the last thing open is a demo, with a program called the same
        {
            var other = Path.Combine(s.Root, "steam", "Full Demo", "Full.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(other)!);
            File.WriteAllText(other, "");
            s.Handheld.Running.Add(new(9, other, 1, true, true));
            s.Hub.Tick();
            s.CloseGame();
        }
        else // Steam was writing its files when SoraKami started, or the disk of the game was not in
        {
            s.Handheld.Library.Clear();
            s.Hub.Reload();
        }
        s.Show();
        s.Press(Pad.A, Pad.RB);
        await s.Game.Mods.Recommended.Single().RemoveCommand.ExecuteAsync(null);
        Assert.Equal((false, "Better quitado. El juego está como antes."), (File.Exists(file), s.Main.Toast));
    }

    [AvaloniaFact]
    public async Task Why_it_cannot_be_installed_is_not_covered_by_another_message()
    {
        using var s = new Stage().Show();
        s.Download("mystery.zip", "x.asi");
        var broken = Path.Combine(s.Handheld.DataFolder, "mods", "full", "1");
        Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken, "mod.json"), "{");
        s.Press(Pad.A, Pad.RB);
        await s.Game.Mods.MoreCommand.ExecuteAsync(null);
        Assert.Contains("dañado", s.Game.Mods.Warning);
        s.Handheld.Running.Add(new(9, Path.Combine(s.GameFolder, "bin", "Full.exe"), 1, true, true));
        await s.Game.Mods.Others.Single().InstallCommand.ExecuteAsync(null);
        Assert.Contains("Cierra el juego", s.Main.Toast);
        Assert.Contains("dañado", s.Game.Mods.Warning);
    }

    [AvaloniaFact]
    public void A_long_message_is_seen_whole()
    {
        using var s = new Stage().Show((860, 430));
        s.Main.Say(string.Join(" ", Enumerable.Repeat("Ocupará el sitio de otro mod que pusiste a mano.", 7)) + " Pulsa otra vez para instalarlo.");
        s.Settle();
        var message = s.Window!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "Toast");
        Assert.True(message.TextLayout.Height <= message.Bounds.Height + .5 && message.TextLayout.TextLines.Count > 3);
        Assert.InRange(message.TranslatePoint(new(0, message.Bounds.Height), s.Window!)!.Value.Y, 0, 430);
        Assert.True(s.Main.CanGoBack);
        s.Press(Pad.B);
        Assert.False(s.Main.CanGoBack);
    }

    [AvaloniaFact]
    public void Mods_put_by_hand_reach_the_history_one_by_one()
    {
        using var s = new Stage();
        foreach (var f in new[] { "dxgi.dll", "other.asi", "better.dll" }) File.WriteAllText(Path.Combine(s.GameFolder, "bin", f), "mine");
        s.StartGame("Full");
        foreach (var f in s.Handheld.Play(150)) s.Hub.Session!.Add(f);
        s.CloseGame();
        Assert.Equal(["Better", "dxgi.dll", "other.asi"], s.Hub.Log.Read("full").Single().Conditions.ModsByHand!);
    }

    [AvaloniaFact]
    public void The_history_calls_the_mods_as_it_always_has()
    {
        using var s = new Stage();
        var game = Path.Combine(s.Root, "steam", "Unreal", "P");
        foreach (var f in new[]
        {
            "Binaries/Win64/P.exe", "Binaries/Win64/dsound.dll", "Binaries/Win64/dsound.ini", "Binaries/Win64/Fix.asi", "Binaries/Win64/Fix.ini",
            "Binaries/Win64/dwmapi.dll", "Binaries/Win64/ue4ss/UE4SS.dll", "Binaries/Win64/ue4ss/Mods/a/main.lua", "Content/Paks/P.pak",
            "Content/Paks/~mods/Cool_P.pak", "Content/Paks/~mods/Cool_P.ucas", "Content/Paks/~mods/Cool_P.utoc", "Content/Paks/LogicMods/Logic.pak",
            "Content/Paks/~mods/Suit/Suit_P.pak", "Content/Paks/~mods/Suit/__folder_managed_by_vortex", "Content/Paks/~mods/vortex.deployment.json",
        })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(game, f))!);
            File.WriteAllText(Path.Combine(game, f), f.EndsWith(".json") ? """{"version":1,"files":[{"relPath":"Suit\\Suit_P.pak","source":"Suit-1-1-0-1717171717"}]}""" : "x");
        }
        s.Handheld.Library.Add(new(3, "Unreal", Path.GetDirectoryName(game)!, "1"));
        s.Hub.Reload();
        s.Handheld.Running.Add(new(8, Path.Combine(game, "Binaries", "Win64", "P.exe"), 1, true, true));
        s.Hub.Tick();
        // With other names, every game would seem to have other mods since the last time.
        Assert.Equal(["Cool_P.pak", "Fix.asi", "Logic.pak", "Suit_P.pak", "dsound.dll", "dwmapi.dll"], s.Hub.Session!.Snapshot().Conditions.ModsByHand!.Order(StringComparer.Ordinal));
    }

    [AvaloniaFact]
    public async Task No_mods_in_games_with_anti_cheat()
    {
        using var s = new Stage();
        Directory.CreateDirectory(Path.Combine(s.GameFolder, "EasyAntiCheat"));
        s.Download("better-1.zip", "better.dll");
        s.Show();
        s.Press(Pad.A, Pad.RB);
        await s.Game.Mods.Recommended.Single().InstallCommand.ExecuteAsync(null);
        Assert.Contains("No instalo mods", s.Main.Toast);
        Assert.False(File.Exists(Path.Combine(s.GameFolder, "bin", "better.dll")));
    }

    [AvaloniaFact]
    public void Trophies_are_marked_counted_and_revealed()
    {
        using var s = new Stage().Show();
        s.Press(Pad.A, Pad.LB);
        var t = s.Game.Trophies;
        Assert.Equal("0 de 3", t.Score);
        Assert.Equal("Primer jefe", t.Selected!.Name);
        Assert.Equal("Pega fuerte.", t.How);
        s.Shot("6-trophies");
        t.ToggleDoneCommand.Execute(null);
        Assert.Equal("1 de 3", t.Score);
        Assert.DoesNotContain(t.Rows, r => r.Id == "A");

        t.Selected = t.Rows.First(r => r.Id == "C");
        Assert.DoesNotContain("muere", t.Description);
        t.RevealCommand.Execute(null);
        Assert.Contains("muere", t.Description);

        t.Selected = t.Rows.First(r => r.Id == "B");
        for (int i = 0; i < 10; i++) t.CountCommand.Execute("1");
        Assert.Equal("2 de 3", t.Score);
        t.PickCommand.Execute("Done");
        Assert.Equal(["A", "B"], t.Rows.Select(r => r.Id).Order());
        t.Selected = t.Rows.First(r => r.Id == "A");
        t.Note = "fácil";
        Assert.Equal("fácil", t.Note);
    }

    [AvaloniaFact]
    public void From_a_trophy_A_goes_to_its_guide_and_the_notes_can_be_left()
    {
        using var s = new Stage().Show();
        s.Press(Pad.A, Pad.LB, Pad.Down);
        Assert.IsType<ListBoxItem>(s.Focused);
        s.Press(Pad.A);
        Assert.Equal("Ya lo tengo", (s.Focused as Button)?.Content);
        s.Window!.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible).Focus();
        s.Press(Pad.Up);
        Assert.IsType<Button>(s.Focused);
    }

    [AvaloniaFact]
    public void Without_a_connection_the_trophies_seen_before_are_still_there()
    {
        using var s = new Stage { Online = false }.Show();
        s.Press(Pad.A, Pad.LB);
        Assert.Contains("Steam no responde", s.Game.Trophies.Nothing);
        s.Online = true;
        s.Press(Pad.LB, Pad.RB);
        Assert.Equal("0 de 3", s.Game.Trophies.Score);
        s.Online = false;
        s.Press(Pad.B, Pad.B, Pad.A, Pad.LB);
        Assert.Equal("0 de 3", s.Game.Trophies.Score);
        Assert.Equal(3, s.Game.Trophies.Rows.Count);
    }

    [AvaloniaFact]
    public void Any_program_can_be_added_as_a_game()
    {
        using var s = new Stage().Show();
        s.Handheld.Running.Add(new(50, "/games/Other Game/other.exe", 9, true, true));
        s.Main.Settings.ChooseCommand.Execute(null);
        s.Settle();
        s.Main.Settings.AddCommand.Execute(s.Main.Settings.Programs.Single());
        Assert.Equal("other", s.Game.Name);
        s.Hub.Tick();
        Assert.Equal("other", s.Hub.Active!.Profile.Name);
    }

    [AvaloniaFact]
    public void With_another_limit_nothing_is_left_of_what_was_measured()
    {
        using var s = new Stage();
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(60, Auto: false));
        s.StartGame("Full");
        s.ShowWidget();
        foreach (var f in s.Handheld.Play(28)) s.Hub.Session!.Add(f);
        s.Settle();
        var graph = s.Window!.GetVisualDescendants().OfType<Graph>().Single();
        Assert.True(graph.IsEffectivelyVisible);
        Assert.Equal(Mood.Startled, s.Widget.Game!.Performance.Mood); // 48 is not 60
        s.Widget.Game.Performance.PickCommand.Execute("40");
        s.Settle();
        Assert.Equal((false, null, false), (s.Widget.Game.Performance.HasNumbers, s.Widget.Game.Performance.Average, graph.IsEffectivelyVisible));
    }

    [AvaloniaFact]
    public void The_widget_shows_the_open_game_and_everything_in_it_can_be_reached()
    {
        using var s = new Stage();
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(60));
        s.StartGame("Full");
        s.ShowWidget();
        foreach (var f in s.Handheld.Play(28)) s.Hub.Session!.Add(f);
        s.Settle();
        Assert.Equal("Ajustado a 40", s.Widget.Game!.Performance.Headline);
        s.Widget.Game.Performance.FeelCommand.Execute("Blurry");
        s.Settle();
        s.Shot("8-widget");
        WalkEverywhere(s, () => { });
        AllInside(s, "FPS");
        s.Press(Pad.RB);
        Assert.True(s.Widget.OnTrophies);
        s.Shot("9-widget-trophies");
        WalkEverywhere(s, () => s.Widget.Game!.Trophies.Selected = s.Widget.Game.Trophies.Rows[1]); // the one with a counter
        AllInside(s, "Trofeos");
        s.Press(Pad.RB);
        Assert.Equal("Hablar", s.Widget.Assistant.Main.Text);
        WalkEverywhere(s, () => { });
        AllInside(s, "Voz");
        s.Press(Pad.RB, Pad.LB, Pad.Down, Pad.Right, Pad.A);
        Assert.Equal("Activar", s.Widget.Assistant.Main.Text);
        WalkEverywhere(s, () => { });
        AllInside(s, "Activar");
        s.Press(Pad.B);
        Assert.Equal((true, "Hablar"), (s.Window!.IsVisible, s.Widget.Assistant.Main.Text));
        s.Press(Pad.B);
        Assert.False(s.Window.IsVisible);
    }

    [AvaloniaFact]
    public void The_widget_changes_the_open_game_at_once()
    {
        using var s = new Stage();
        s.StartGame("Full");
        s.ShowWidget();
        s.Press(Pad.A); // it starts on the FPS first
        Assert.Equal(new Performance.Setting(true, 120), s.Handheld.Amd.State.Cap);
        s.Press(Pad.RB);
        var t = s.Widget.Game!.Trophies;
        Assert.Equal("Primer jefe", t.Title);
        s.Widget.NextCommand.Execute(null);
        Assert.Equal("Coleccionista", t.Title);
        s.Widget.PreviousCommand.Execute(null);
        t.ToggleDoneCommand.Execute(null);
        Assert.Equal("1 de 3", t.Score);
        s.CloseGame();
        Assert.False(s.Widget.HasGame);
        Assert.Equal("Ningún juego abierto", s.Widget.Name);
        s.Shot("10-widget-empty");
        for (int i = 0; i < 3; i++) { s.Press(Pad.RB); Assert.NotNull(s.Focused); } // though two of them look the same
    }

    [AvaloniaFact]
    public void Trophies_marked_in_one_window_are_there_in_the_other()
    {
        using var s = new Stage();
        s.Show();
        s.StartGame("Full");
        s.Game.Tab = 2;
        s.Settle();
        var app = s.Game.Trophies;
        s.ShowWidget();
        s.Press(Pad.RB);
        s.Widget.Game!.Trophies.ToggleDoneCommand.Execute(null); // Primer jefe
        s.Settle();
        Assert.Equal("1 de 3", app.Score);
        Assert.Equal("Coleccionista", app.Title);
        app.CountCommand.Execute("1");
        s.Settle();
        Assert.Equal("1 de 10", s.Widget.Game.Trophies.Rows.Single(r => r.Id == "B").View.Mark is { Count: var n } ? $"{n} de 10" : "");
        var saved = new Trophies.TrophyProgress(Path.Combine(s.Handheld.DataFolder, "trophies", "full.progress.json"));
        Assert.True(saved["A"].Done);
        Assert.Equal(1, saved["B"].Count);
    }

    [AvaloniaFact]
    public void A_broken_mod_record_does_not_stop_the_game_from_being_followed()
    {
        using var s = new Stage();
        var record = Path.Combine(s.Handheld.DataFolder, "mods", "full", "x", "mod.json");
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        File.WriteAllText(record, "");
        s.Show();
        s.StartGame("Full");
        Assert.NotNull(s.Hub.Session);
        s.Game.Tab = 1;
        s.Settle();
        Assert.Contains("dañado", s.Game.Mods.Warning);
    }

    [AvaloniaFact]
    public void Hidden_by_the_clock_it_waits_and_catches_up_when_shown()
    {
        using var s = new Stage().Show();
        s.Window!.Hide();
        s.StartGame("Full");
        Assert.IsType<LibraryModel>(s.Main.Screen);
        s.Window.Show();
        s.Settle();
        Assert.Equal("Full", s.Game.Name);
    }

    [AvaloniaFact]
    public void Measuring_starts_again_if_it_stops_but_not_for_ever()
    {
        using var s = new Stage();
        s.StartGame("Full");
        for (int i = 0; i < 6; i++) { s.Handheld.BreakMeasuring("se ha parado", null); s.Hub.Tick(); }
        Assert.Equal(3, s.Handheld.TimesMeasured);
    }

    [AvaloniaFact]
    public void Small_and_large_screens_show_everything_inside()
    {
        foreach (var size in new[] { (860, 430), (1280, 672), (1920, 1080) })
        {
            using var s = new Stage().Show(size);
            AllInside(s, $"{size}, games");
            s.Press(Pad.A);
            for (int tab = 0; tab < 3; tab++, s.Press(Pad.RB))
                AllInside(s, $"{size}, tab {tab}");
        }
    }

    private static void AllInside(Stage s, string where)
    {
        foreach (var b in s.Window!.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 0))
            Assert.True(b.TranslatePoint(new(b.Bounds.Width, 0), s.Window!)!.Value.X <= s.Window!.Bounds.Width, $"{Name(b)} sticks out in {where}");
    }

    private static List<InputElement> Reachable(Stage s) =>
        [.. s.Window!.GetVisualDescendants().OfType<InputElement>().Where(c => c is Button { TemplatedParent: null } or ListBoxItem or TextBox && c is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true })];
    private static string Name(InputElement e) => (e as ContentControl)?.Content?.ToString() ?? e.GetType().Name;
    private static void Focus(Stage s, string content) =>
        s.Window!.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == content).Focus();

    [AvaloniaFact]
    public void What_is_chosen_in_one_window_is_seen_in_the_other()
    {
        using var s = new Stage([new("full", file => file != "game.json" ? null : """
            {"id":"full","name":"Full","steamAppId":1,"exe":"Full.exe","antiCheat":"none",
             "settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{"frameCap":{"key":"Video/Cap","values":["30","60"]}}}}
            """)]);
        File.WriteAllText(s.SettingsPath, "[Video]\nCap=60\n");
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(60));
        s.Show();
        s.StartGame("Full");
        var window = s.Game.Performance;
        s.ShowWidget();
        var panel = s.Widget.Game!.Performance;
        Assert.Equal((true, true), (window.Is60, panel.Is60));

        var changes = new List<string?>();
        window.PropertyChanged += (_, c) => changes.Add(c.PropertyName);
        panel.PickCommand.Execute("30");
        s.Settle();
        Assert.Equal((true, false), (window.Is30, window.Is60));
        Assert.Contains(string.Empty, changes); // and the screen has been told
        Assert.Equal(["Prepara el juego para 30 FPS"], window.Advice.Select(a => a.Title));
        window.PickCommand.Execute("60");
        s.Settle();
        Assert.Equal((true, 0), (panel.Is60, panel.Advice.Count));
        panel.StepCommand.Execute("5");
        Assert.Equal((50, 50, true), (panel.Custom, window.Custom, window.IsCustom));
        window.UndoCommand.Execute(null);
        Assert.Equal(panel.Auto, window.Auto);

        s.CloseGame();
        window.PickCommand.Execute("30");
        Assert.Equal(["Prepara el juego para 30 FPS"], window.Advice.Select(a => a.Title));
    }

    [AvaloniaFact]
    public void A_game_that_draws_nothing_is_not_said_to_run_well()
    {
        using var s = new Stage().Show();
        s.Handheld.Capable = 90;
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(60));
        s.StartGame("Full");
        for (int i = 0; i < 5; i++) s.Hub.Tick();
        Assert.Equal("Midiendo…", s.Game.Performance.Headline); // it has not begun
        Play(6);
        Assert.Equal(("Va fino", true), (s.Game.Performance.Headline, s.Game.Performance.HasNumbers));
        s.Hub.Tick();
        s.Hub.Tick();
        Assert.Equal("Va fino", s.Game.Performance.Headline); // a moment is nothing
        s.Hub.Tick();
        Assert.Equal(("En pausa", "El juego está parado o minimizado. Antes iba a 60 FPS. Vuelve a él y sigo midiendo.", false),
            (s.Game.Performance.Headline, s.Game.Performance.Detail, s.Game.Performance.HasNumbers));
        Assert.Contains("FPS: sin medir", string.Join('\n', Facts.Now(s.Hub)));
        s.Shot("paused");
        s.Hub.SetPlan(s.Hub.Active!, new(40));
        Assert.Equal("En pausa", s.Game.Performance.Headline); // choosing does not wake it up
        Play(1);
        Assert.Equal("Midiendo…", s.Game.Performance.Headline);
        Play(6);
        Assert.Equal(("Va fino", "40"), (s.Game.Performance.Headline, s.Game.Performance.Fps));

        void Play(double seconds) { foreach (var f in s.Handheld.Play(seconds)) s.Hub.Session!.Add(f); s.Settle(); }
    }

    [AvaloniaFact]
    public void A_game_that_ignores_the_limit_is_not_said_to_run_well()
    {
        using var s = new Stage().Show();
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(40));
        s.StartGame("Full");
        s.Handheld.Deaf = true;
        s.Handheld.Capable = 115;
        foreach (var f in s.Handheld.Play(12)) s.Hub.Session!.Add(f);
        s.Settle();
        Assert.Equal(("Este juego no hace caso al límite", "115"), (s.Game.Performance.Headline, s.Game.Performance.Fps));
        Assert.Equal("El driver tiene puesto el límite de 40, pero el juego va a 115. Si el juego tiene su propio límite de FPS, ponlo en 40 en sus opciones.", s.Game.Performance.Detail);
        s.Shot("ignored");
        s.Handheld.Screen = ScreenMode.Window;
        foreach (var f in s.Handheld.Play(6)) s.Hub.Session!.Add(f);
        s.Settle();
        Assert.Equal("El juego va a 115 con el límite en 40: el de AMD solo es seguro en pantalla completa exclusiva, y ahora está en ventana o sin bordes. Si el juego tiene su propio límite de FPS, ponlo en 40 en sus opciones.", s.Game.Performance.Detail);
        Assert.Contains("Pantalla: en ventana o sin bordes", Facts.Now(s.Hub));
        Assert.Contains(s.Game.Performance.Advice, a => a.Title == "Pon el juego en pantalla completa exclusiva");
        s.Shot("ignored-window");
    }
}
