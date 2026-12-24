using Avalonia.Headless.XUnit;
using SoraKami.App.Models;
using SoraKami.Games;
using SoraKami.Performance;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>What is agreed on with the player: when it is done, how it goes back, and whether it has helped.</summary>
public class HubTests
{
    private const string Original = "[Video]\nBlur=1\nScale=25\n";

    private static KnownGame Full(GameHub hub) => hub.Games.First(g => g.Profile.Id == "full");
    private static string Read(Stage s) => File.ReadAllText(s.SettingsPath);

    private static Stage Playing()
    {
        var s = new Stage();
        s.Hub.SetPlan(Full(s.Hub), new(60, Auto: false));
        s.StartGame("Full");
        return s;
    }

    private static SavedGame Agree(Stage s, params (string Name, string Value)[] asked)
    {
        var now = s.Hub.SituationOf(Full(s.Hub), Assert.Fail);
        return s.Hub.Carry(Full(s.Hub), Proposals.Read(asked.ToDictionary(a => a.Name, a => a.Value), now)!, now);
    }

    private static void Play(Stage s, double seconds) { foreach (var f in s.Handheld.Play(seconds)) s.Hub.Session!.Add(f); }

    /// <summary>The first look sees that the game has gone, and the next one does what was waiting for it.</summary>
    private static void Close(Stage s) { s.CloseGame(); s.Hub.Tick(); }

    [AvaloniaFact]
    public void The_driver_changes_at_once_and_the_game_when_it_is_closed()
    {
        using var s = Playing();
        var told = new List<string>();
        s.Hub.Message += told.Add;
        Agree(s, ("limite", "40"), ("ris", "50"), ("motionBlur", "0"));
        Assert.Equal((new Setting(true, 40), new Setting(true, 50)), (s.Handheld.Amd.State.Cap, s.Handheld.Amd.State.Ris));
        Assert.Equal(Original, Read(s));
        // Meanwhile it counts as done, so nobody proposes it again.
        var now = s.Hub.SituationOf(Full(s.Hub), Assert.Fail);
        Assert.Equal(("0", "1", 40), (now.Settings[Option.MotionBlur], now.Meanwhile![Option.MotionBlur], now.Target));
        Agree(s, ("renderScaleMin", "50"));
        s.Hub.Tick();
        Assert.Equal(Original, Read(s));

        Close(s);
        Assert.Equal("[Video]\nBlur=0\nScale=50\n", Read(s));
        Assert.Equal(["Ya he cambiado los gráficos de Full. Lo verás la próxima vez que lo abras."], told);
        Assert.False(s.Handheld.Amd.State.Ris!.Value.On);
        Assert.Equal(new Setting(true, 50), s.Hub.SituationOf(Full(s.Hub), Assert.Fail).Driver.Ris); // but it will be, so nobody proposes it
        s.StartGame("Full");
        Assert.True(s.Handheld.Amd.State.Ris!.Value.On); // it was for this game
        Close(s);
        Assert.Single(told);
    }

    [AvaloniaTheory, InlineData(true), InlineData(false)]
    public void It_is_done_although_the_app_is_closed_first(bool closedMeanwhile)
    {
        using var s = Playing();
        Agree(s, ("motionBlur", "0"));
        s.Hub.Dispose();
        if (closedMeanwhile) s.Handheld.Running.Clear();
        using var again = new GameHub(s.Handheld, [Stage.Full]);
        again.Tick();
        if (!closedMeanwhile)
        {
            Assert.Equal(Original, Read(s));
            s.Handheld.Running.Clear();
            again.Tick();
            again.Tick();
        }
        Assert.Equal(Original.Replace("Blur=1", "Blur=0"), Read(s));
    }

    [AvaloniaFact]
    public void What_is_agreed_on_just_as_the_game_closes_is_done_too()
    {
        using var s = Playing();
        var now = s.Hub.SituationOf(Full(s.Hub), Assert.Fail);
        Close(s);
        s.Hub.Carry(Full(s.Hub), Proposals.Read(new Dictionary<string, string> { ["motionBlur"] = "0" }, now)!, now);
        s.Hub.Tick();
        Assert.Contains("Blur=0", Read(s));
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void It_waits_for_its_own_game_whatever_else_is_played(bool meanwhile)
    {
        using var s = Playing();
        var told = new List<string>();
        s.Hub.Message += told.Add;
        Agree(s, ("motionBlur", "0"));
        s.StartGame("Plain", 8); // with the other still behind
        Assert.Equal("Plain", s.Hub.Active!.Profile.Name);
        s.Handheld.Running.RemoveAll(p => p.Id == 8);
        s.Handheld.Running[0] = s.Handheld.Running[0] with { HasWindow = false, InFront = false };
        for (int i = 0; i < 3; i++) s.Hub.Tick();
        Assert.Null(s.Hub.Active);
        Assert.Equal((Original, 0), (Read(s), told.Count));
        if (meanwhile) s.StartGame("Plain", 8);
        s.Handheld.Running.RemoveAll(p => p.Id != 8); // closed, perhaps while the other is played
        s.Hub.Tick();
        Close(s);
        Assert.Equal(Original.Replace("Blur=1", "Blur=0"), Read(s));
        Assert.StartsWith("Ya he cambiado", Assert.Single(told));
    }

    [AvaloniaFact]
    public void What_only_changes_the_game_leaves_the_driver_alone()
    {
        using var s = Playing();
        Play(s, 60);
        s.Handheld.Amd.Changing = () => throw new DriverException("El driver de AMD no contesta.");
        var before = Agree(s, ("motionBlur", "0"));
        s.Hub.Return(Full(s.Hub), before);
        Assert.Null(s.Hub.Session!.Failed);
        Assert.Equal(48, s.Hub.Session.WithThis.AvgFps, 1); // and what has been measured goes on counting
    }

    [AvaloniaFact]
    public void How_it_goes_is_what_has_been_measured_since_the_last_change()
    {
        using var s = Playing();
        double Fps() => s.Hub.SituationOf(Full(s.Hub), Assert.Fail).Stats.AvgFps;
        Play(s, 120);
        Assert.Equal(48, Fps(), 1);
        s.Hub.SetPlan(Full(s.Hub), new(30, Auto: false));
        Play(s, 20);
        Assert.InRange(Fps(), 40, 47); // too little yet, so what came before counts too
        Play(s, 60);
        Assert.Equal(30, Fps(), 1);
    }

    [AvaloniaFact]
    public void The_last_game_is_also_told_with_the_limit_that_there_was()
    {
        using var s = Playing();
        s.Handheld.Capable = 100;
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 90) }; // in the panel of AMD
        Play(s, 600);
        Assert.Equal("límite 90", Tab().CapText);
        Close(s);
        var last = Tab();
        Assert.Equal(("Última partida", "límite 90"), (last.Headline, last.CapText));

        PerformanceModel Tab() => new(s.Hub, Full(s.Hub), Assert.Fail, () => { });
    }

    [AvaloniaFact]
    public void Everything_goes_back_to_how_it_was()
    {
        using var s = Playing();
        var driver = s.Handheld.Amd.State with { Cap = new(true, 60) };
        Assert.False(s.Hub.CanUndo(Full(s.Hub)));
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("limite", "40"), ("ris", "50"), ("motionBlur", "0"));
        Close(s);
        s.StartGame("Full");
        Agree(s, ("para", "fluidez"), ("limite", "30"), ("renderScaleMin", "50")); // and this has not even been done
        Assert.True(s.Hub.CanUndo(Full(s.Hub)));

        Assert.StartsWith("Hecho. Los gráficos del propio juego vuelven", s.Hub.Undo(Full(s.Hub)));
        Assert.Equal((driver, new GamePlan(60, Auto: false), null), (s.Handheld.Amd.State, s.Hub.Saved("full").Plan, s.Hub.Saved("full").Trial));
        Assert.Equal("1", s.Hub.SituationOf(Full(s.Hub), Assert.Fail).Settings[Option.MotionBlur]);
        Assert.False(s.Hub.CanUndo(Full(s.Hub)));
        Close(s);
        Assert.Equal(Original, Read(s));
        Assert.Equal(new(new GamePlan(60, Auto: false), s.Hub.Saved("full").ExePath), s.Hub.Saved("full"));
    }

    [AvaloniaFact]
    public void What_has_just_been_agreed_on_can_be_taken_back_alone()
    {
        using var s = Playing();
        var game = Full(s.Hub);
        Agree(s, ("limite", "40"), ("motionBlur", "0"));
        var (driver, saved) = (s.Handheld.Amd.State, s.Hub.Saved("full"));
        s.Hub.Return(game, Agree(s, ("limite", "30"), ("ris", "50"), ("renderScaleMin", "50"), ("motionBlur", "1")));
        Assert.Equal((driver, saved), (s.Handheld.Amd.State, s.Hub.Saved("full")));
        Close(s);
        Assert.Equal(Original.Replace("Blur=1", "Blur=0"), Read(s));
    }

    [AvaloniaFact]
    public void What_has_not_helped_is_taken_back_and_the_rest_stays()
    {
        using var s = Playing();
        var game = Full(s.Hub);
        s.Handheld.Capable = 45;
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("limite", "40"), ("ris", "50"), ("renderScaleMin", "50"));
        Close(s);
        s.StartGame("Full");
        Play(s, 190);
        s.Hub.Keep(game);
        Agree(s, ("para", "fluidez"), ("limite", "30"), ("ris", "80"), ("motionBlur", "0"), ("renderScaleMin", "25"));
        Close(s);
        s.StartGame("Full");
        s.Handheld.Capable = 20;
        Play(s, 190);
        Assert.False(s.Hub.Judge(game)!.Good);
        Assert.Equal(4, s.Hub.Saved("full").Trial!.What.Count);

        s.Hub.TakeBack(game);
        Assert.Null(s.Hub.Judge(game));
        Assert.Equal((40, 50), (s.Hub.Saved("full").Plan.Target, s.Handheld.Amd.State.Ris!.Value.Value));
        Close(s);
        Assert.Equal("[Video]\nBlur=1\nScale=50\n", Read(s));
        Assert.True(s.Hub.CanUndo(game)); // what was good can still be undone
        s.Hub.Undo(game);
        Assert.Equal((Original, 60), (Read(s), s.Hub.Saved("full").Plan.Target));
        Assert.False(s.Hub.CanUndo(game));
    }

    [AvaloniaFact]
    public void Taking_back_the_only_change_leaves_nothing_to_undo()
    {
        using var s = Playing();
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("limite", "40"));
        s.Hub.TakeBack(Full(s.Hub));
        Assert.False(s.Hub.CanUndo(Full(s.Hub)));
    }

    [AvaloniaFact]
    public void Going_back_to_the_limit_that_was_there_leaves_nothing_to_undo()
    {
        using var s = Playing();
        Agree(s, ("limite", "40"));
        Assert.True(s.Hub.CanUndo(Full(s.Hub)));
        Agree(s, ("limite", "60"));
        Assert.False(s.Hub.CanUndo(Full(s.Hub)));
        Agree(s, ("motionBlur", "0"));
        Assert.True(s.Hub.CanUndo(Full(s.Hub))); // not even done yet
    }

    [AvaloniaTheory]
    [InlineData(false, false)] [InlineData(true, false)] [InlineData(false, true)] [InlineData(true, true)]
    public void Taking_back_a_limit_leaves_the_one_of_another_program(bool all, bool since)
    {
        using var s = Playing();
        if (!since) Another();
        var before = Agree(s, ("limite", "40"));
        Assert.Equal(new Setting(true, 40), s.Handheld.Amd.State.Cap);
        if (since) Another();
        if (all) s.Hub.Undo(Full(s.Hub)); else s.Hub.Return(Full(s.Hub), before);
        Assert.Equal(new Setting(true, 90), s.Handheld.Amd.State.Cap);
        Assert.False(s.Hub.Session!.Limits);

        void Another()
        {
            s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 90) };
            Play(s, 6);
            Assert.False(s.Hub.Session!.Limits); // it has noticed
        }
    }

    [AvaloniaFact]
    public void What_was_already_so_is_not_turned_on_again_after_the_driver_has_refused_the_rest()
    {
        using var s = new Stage();
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(true, 50) };
        s.Hub.SetPlan(Full(s.Hub), new(60, Auto: false, Driver: new(Ris: new(true, 50))));
        s.Handheld.Amd.Changing = () => throw new DriverException("no");
        s.StartGame("Full"); // it refuses the limit, and RIS was already so
        s.Handheld.Amd.Changing = () => { };
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) }; // in the panel of AMD
        Agree(s, ("limite", "40"));
        Assert.Equal((new Setting(true, 40), new Setting(false, 50)), (s.Handheld.Amd.State.Cap!.Value, s.Handheld.Amd.State.Ris!.Value));
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void Undoing_is_not_said_to_be_done_when_the_driver_does_not_obey(bool askedAgain)
    {
        using var s = Playing();
        var before = s.Handheld.Amd.State;
        Agree(s, ("ris", "50"));
        s.Handheld.Amd.Changing = () => throw new DriverException("El driver de AMD no contesta.");
        Assert.Equal("El driver de AMD no contesta.", s.Hub.Undo(Full(s.Hub)));
        s.Handheld.Amd.Changing = () => { };
        Assert.True(s.Hub.CanUndo(Full(s.Hub)));
        if (askedAgain) Assert.Equal("Todo vuelve a estar como antes.", s.Hub.Undo(Full(s.Hub))); else Close(s);
        Assert.Equal(before with { Cap = null }, s.Handheld.Amd.State with { Cap = null });
        Assert.False(s.Hub.CanUndo(Full(s.Hub)));
    }

    [AvaloniaTheory]
    [InlineData(false, false)] [InlineData(false, true)] [InlineData(true, false)] [InlineData(true, true)]
    public void What_the_player_has_put_in_the_driver_meanwhile_stays(bool judged, bool on)
    {
        using var s = Playing();
        var game = Full(s.Hub);
        Agree(s, ("ris", "50"));
        Play(s, 190);
        var before = Agree(s, ("para", "imagen"), ("rsr", "sí"));
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(on, 80) }; // in the panel of AMD
        if (judged) s.Hub.TakeBack(game); else s.Hub.Return(game, before);
        Assert.Equal((false, new Setting(on, 80)), (s.Handheld.Amd.State.Rsr!.Value.On, s.Handheld.Amd.State.Ris!.Value));
        s.Hub.Return(game, Agree(s, ("ris", "30"))); // and that is where something else goes back to
        Assert.Equal(new Setting(on, 80), s.Handheld.Amd.State.Ris);
        Close(s);
        Assert.Equal((new Setting(on, 80), null), (s.Handheld.Amd.State.Ris, s.Hub.Saved("full").Plan.Driver));
    }

    [AvaloniaFact]
    public void Taking_back_what_was_agreed_on_leaves_what_the_player_had_put_while_thinking()
    {
        using var s = Playing();
        Agree(s, ("ris", "50"));
        var now = s.Hub.SituationOf(Full(s.Hub), Assert.Fail);
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(true, 20) }; // with "50 % → 80 %" on the screen
        var before = s.Hub.Carry(Full(s.Hub), Proposals.Read(new Dictionary<string, string> { ["ris"] = "80" }, now)!, now);
        Assert.Equal(new Setting(true, 80), s.Handheld.Amd.State.Ris);
        s.Hub.Return(Full(s.Hub), before);
        Assert.Equal(new Setting(true, 20), s.Handheld.Amd.State.Ris);
    }

    [AvaloniaFact]
    public void What_was_turned_off_while_thinking_does_not_come_back_with_what_has_not_helped()
    {
        using var s = Playing();
        Agree(s, ("ris", "50"));
        Play(s, 190);
        var now = s.Hub.SituationOf(Full(s.Hub), Assert.Fail);
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) };
        s.Hub.Carry(Full(s.Hub), Proposals.Read(new Dictionary<string, string> { ["para"] = "fluidez", ["limite"] = "40" }, now)!, now);
        Close(s);
        s.StartGame("Full"); // SoraKami no longer knows who had turned it off
        Play(s, 190);
        s.Hub.TakeBack(Full(s.Hub));
        Assert.False(s.Handheld.Amd.State.Ris!.Value.On);
    }

    [AvaloniaFact]
    public void Two_changes_that_are_judged_together_do_not_forget_what_was_turned_off_in_between()
    {
        using var s = Playing();
        Agree(s, ("ris", "50"));
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("limite", "40"));
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) };
        Agree(s, ("para", "fluidez"), ("rsr", "sí")); // nobody had judged the other one
        Close(s);
        s.StartGame("Full");
        Assert.False(s.Handheld.Amd.State.Ris!.Value.On);
        s.Hub.TakeBack(Full(s.Hub));
        Assert.False(s.Handheld.Amd.State.Ris!.Value.On);
    }

    [AvaloniaFact]
    public void The_automatic_by_hand_does_not_make_theirs_a_limit_that_was_said()
    {
        using var s = Playing();
        Agree(s, ("limite", "40"));
        s.Hub.SetPlan(Full(s.Hub), s.Hub.PlanOf(Full(s.Hub)) with { Auto = true });
        s.Hub.Undo(Full(s.Hub));
        Assert.Equal(new GamePlan(60), s.Hub.Saved("full").Plan);
    }

    [AvaloniaFact]
    public void The_limit_by_hand_is_still_known_after_going_through_it()
    {
        using var s = Playing(); // 60 by hand
        var game = Full(s.Hub);
        s.Handheld.Capable = 90;
        Agree(s, ("limite", "40"));
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("limite", "60"));
        Play(s, 190);
        Assert.Equal("Va más fluido", s.Hub.Judge(game)?.Title);
        s.Hub.TakeBack(game);
        Assert.Equal((40, 60), (s.Hub.Saved("full").Plan.Target, s.Hub.Saved("full").Before?.Target));
    }

    [AvaloniaFact]
    public void Undoing_a_game_that_is_closed_does_not_touch_the_driver_of_the_one_that_is_open()
    {
        using var s = Playing();
        Agree(s, ("ris", "50"));
        Close(s);
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Folder?.EndsWith("Plain") == true), new(30, Auto: false));
        s.StartGame("Plain");
        s.Hub.Undo(Full(s.Hub));
        Assert.Equal(new Setting(true, 30), s.Handheld.Amd.State.Cap);
        Assert.False(s.Hub.CanUndo(Full(s.Hub)));
    }

    [AvaloniaFact]
    public void Says_so_when_the_game_no_longer_has_what_was_going_to_change()
    {
        using var s = Playing();
        var told = new List<string>();
        s.Hub.Message += told.Add;
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("motionBlur", "0"));
        File.WriteAllText(s.SettingsPath, "[Video]\nScale=25\n"); // it has been updated
        Close(s);
        Assert.Equal(["Esta versión de Full no tiene los ajustes que íbamos a cambiar."], told);
        Assert.Null(s.Hub.Saved("full").Trial);
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void With_something_else_waiting_nobody_could_tell_which_one_has_helped(bool goingBack)
    {
        using var s = Playing();
        Play(s, goingBack ? 190 : 60); // too little to judge the first one
        Agree(s, ("para", "imagen"), ("renderScaleMin", "100"));
        if (goingBack)
        {
            Close(s);
            s.StartGame("Full");
            Play(s, 190);
            s.Hub.TakeBack(Full(s.Hub)); // when it is closed
        }
        Play(s, 190);
        Assert.Equal((true, null), (s.Hub.Saved("full").Later is not null, s.Hub.Saved("full").Trial));
        Agree(s, ("para", "fluidez"), ("ris", "50"));
        Assert.Null(s.Hub.Saved("full").Trial);
    }

    [AvaloniaFact]
    public void After_going_back_something_else_can_be_agreed_on()
    {
        using var s = Playing();
        Agree(s, ("motionBlur", "0"), ("renderScaleMin", "50"));
        Close(s);
        s.StartGame("Full");
        s.Hub.Undo(Full(s.Hub));
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("ris", "50"));
        Assert.NotNull(s.Hub.Saved("full").Trial);
        Agree(s, ("para", "fluidez"), ("motionBlur", "0"));
        Assert.Null(s.Hub.Saved("full").Trial); // with both at once nobody could tell which one has helped
        Close(s);
        Assert.Equal(Original.Replace("Blur=1", "Blur=0"), Read(s));
        Assert.Equal("Todo vuelve a estar como antes.", s.Hub.Undo(Full(s.Hub)));
        Assert.Equal(Original, Read(s));
    }

    [AvaloniaFact]
    public void What_the_player_picks_by_hand_stays()
    {
        using var s = Playing();
        Agree(s, ("limite", "40"), ("ris", "50"));
        s.Hub.SetPlan(Full(s.Hub), s.Hub.Saved("full").Plan with { Driver = new(Ris: new(true, 50), Rsr: new(true, 80)) });
        Assert.Equal(60, s.Hub.Saved("full").Before?.Target); // the limit is still not theirs
        s.Hub.SetPlan(Full(s.Hub), s.Hub.Saved("full").Plan with { Target = 45 });
        s.Hub.Undo(Full(s.Hub));
        Assert.Equal((new GamePlan(45, Auto: false), new Setting(true, 45)), (s.Hub.Saved("full").Plan, s.Handheld.Amd.State.Cap!.Value));
        Assert.False(s.Handheld.Amd.State.Ris!.Value.On || s.Handheld.Amd.State.Rsr!.Value.On);
    }

    [AvaloniaFact]
    public void What_goes_wrong_is_told_and_waits_for_a_better_moment()
    {
        using var s = Playing();
        var told = new List<string>();
        s.Hub.Message += told.Add;
        Agree(s, ("motionBlur", "0"));
        File.SetAttributes(s.SettingsPath, FileAttributes.ReadOnly);
        Close(s);
        s.Hub.Tick();
        Assert.Equal(["No he podido cambiar los gráficos de Full. Lo intentaré otra vez al cerrar el próximo juego. El fichero de ajustes está protegido como «solo lectura». Quítale esa marca en sus propiedades."], told); // once
        File.SetAttributes(s.SettingsPath, FileAttributes.Normal);
        s.StartGame("Full");
        Close(s);
        Assert.Contains("Blur=0", Read(s));
    }

    [AvaloniaFact]
    public void Does_not_say_that_the_driver_is_not_as_it_was_when_it_is()
    {
        using var s = Playing();
        var told = new List<string>();
        s.Hub.Message += told.Add;
        Play(s, 190);
        Directory.CreateDirectory(Path.Combine(s.Handheld.DataFolder, "sessions.jsonl")); // the disk is full
        Close(s);
        Assert.False(s.Handheld.Amd.State.Cap!.Value.On); // it is as it was
        Assert.DoesNotContain(told, t => t.StartsWith("No he podido dejar el driver como estaba"));
    }

    [AvaloniaFact]
    public void Nor_on_the_FPS_tab_that_it_is_done_when_the_driver_has_refused()
    {
        using var s = Playing();
        Play(s, 60);
        var told = new List<string>();
        var tab = new GameModel(s.Hub, Full(s.Hub), told.Add).Performance;
        tab.FeelCommand.Execute("Stutter");
        s.Handheld.Amd.Changing = () => throw new DriverException("El driver de AMD no contesta.");
        tab.Advice.First(a => a.Advice.Driver is not null).ActCommand.Execute(null);
        s.Handheld.Amd.Changing = () => { };
        tab.Advice.First(a => a.Advice.Driver is not null).ActCommand.Execute(null);
        Assert.Equal(["El driver de AMD no contesta.", "Hecho. Se quitará al cerrar el juego."], told);
    }

    [AvaloniaFact]
    public void What_cannot_be_written_down_is_not_done()
    {
        using var s = Playing();
        var (saved, driver) = (s.Hub.Saved("full"), s.Handheld.Amd.State);
        var full = Directory.CreateDirectory(Path.Combine(s.Handheld.DataFolder, "games.json.omnikami")); // as if the disk were
        Assert.True(Trouble.Expected(Assert.ThrowsAny<Exception>(() => Agree(s, ("limite", "40"), ("motionBlur", "0")))));
        Assert.Equal((saved, driver), (s.Hub.Saved("full"), s.Handheld.Amd.State));
        full.Delete();
        Close(s);
        Assert.Equal(Original, Read(s));
    }

    [AvaloniaFact]
    public void Tells_whether_it_has_helped_once_there_is_enough_play()
    {
        using var s = Playing();
        var game = Full(s.Hub);
        s.Handheld.Capable = 45;
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("limite", "30"));
        Play(s, 170);
        Assert.Null(s.Hub.Judge(game));
        Agree(s, ("para", "fluidez"), ("limite", "no"));
        s.Handheld.Capable = 70;
        Play(s, 190);
        Assert.Equal("Antes: 45 FPS, 45 en los peores momentos y 0 tirones por minuto.\nAhora: 70 FPS, 70 en los peores momentos y 0 tirones por minuto.", s.Hub.Judge(game)!.Text);
        s.Hub.Keep(game);
        Assert.Null(s.Hub.Judge(game));
    }

    [AvaloniaFact]
    public void Nobody_judges_while_the_limit_is_about_to_go_up()
    {
        using var s = Playing();
        var game = Full(s.Hub);
        s.Hub.SetPlan(game, new(60));
        Play(s, 210); // it comes down to 40
        Agree(s, ("para", "fluidez"), ("ris", "50"));
        Play(s, 190);
        Assert.Equal("No noto diferencia", s.Hub.Judge(game)?.Title);
        s.Handheld.Capable = 90;
        Play(s, 20);
        Assert.Null(s.Hub.Judge(game));
    }

    [AvaloniaFact]
    public void To_judge_it_the_limit_has_to_be_ours()
    {
        using var s = Playing();
        var game = Full(s.Hub);
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("ris", "50"));
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 90) }; // somebody else
        s.Handheld.Capable = 80;
        Play(s, 190);
        Assert.Null(s.Hub.Judge(game));
        s.Hub.SetPlan(game, s.Hub.PlanOf(game)); // the player picks the same again
        s.Handheld.Capable = 55;
        Play(s, 190);
        Assert.Equal("Va más fluido", s.Hub.Judge(game)?.Title);
        s.Hub.SetPlan(game, s.Hub.PlanOf(game) with { Target = 40 });
        Assert.Null(s.Hub.Saved("full").Trial);
    }

    [AvaloniaFact]
    public void Nothing_is_judged_by_how_it_ran_with_the_limit_of_another_program()
    {
        using var s = Playing();
        s.Handheld.Capable = 80;
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 90) };
        Play(s, 200);
        Agree(s, ("para", "fluidez"), ("motionBlur", "0"));
        Close(s);
        s.StartGame("Full"); // with ours, which is lower
        Play(s, 200);
        Assert.Null(s.Hub.Judge(Full(s.Hub)));
    }

    [AvaloniaTheory]
    [InlineData("just before it", null)] [InlineData("after it", "No puedo compararlo")] [InlineData("after it, and off again before looking", null)]
    public void What_the_player_turns_on_by_themselves_is_not_thanks_to_the_change(string when, string? said)
    {
        using var s = Playing();
        Play(s, 240);
        if (when.StartsWith("just")) Scale(true);
        Agree(s, ("para", "fluidez"), ("ris", "50")); // which cannot make it any faster
        Assert.Equal(when.StartsWith("after"), s.Hub.Saved("full").Trial is not null); // or it would promise to compare them
        if (when.StartsWith("after")) Scale(true);
        Play(s, 240);
        if (when.EndsWith("looking")) Scale(false);
        Assert.Equal(said, s.Hub.Judge(Full(s.Hub))?.Title);

        void Scale(bool on) // in the panel of AMD or in the one of the console
        {
            s.Handheld.Amd.State = s.Handheld.Amd.State with { Rsr = new(on, 80) };
            s.Handheld.Capable = on ? 58 : 48; // because of that
        }
    }

    [AvaloniaFact]
    public void The_options_of_the_game_are_judged_the_next_time_it_is_played()
    {
        using var s = Playing();
        var game = Full(s.Hub);
        s.Handheld.Capable = 40;
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("motionBlur", "0"));
        Play(s, 190);
        Assert.Null(s.Hub.Judge(game));
        Close(s);
        Assert.Null(s.Hub.Judge(game));
        s.StartGame("Full");
        s.Handheld.Capable = 50;
        Play(s, 190);
        Assert.Equal("Va más fluido", s.Hub.Judge(game)?.Title);
        s.Hub.SetPlan(game, new(30)); // now it runs in another way, because the player wants to
        Play(s, 190);
        Assert.Null(s.Hub.Judge(game));
    }

    [AvaloniaFact]
    public void Starting_the_app_again_is_no_reason_to_forget_what_it_was_to_tell()
    {
        using var s = Playing();
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("ris", "50"), ("motionBlur", "0"));
        Close(s);
        s.Hub.Dispose();
        using var again = new GameHub(s.Handheld, [Stage.Full]);
        s.Handheld.Running.Add(new(9, Path.Combine(s.GameFolder, "bin", "Full.exe"), 1, true, true));
        again.Tick();
        s.Handheld.Capable = 38;
        foreach (var f in s.Handheld.Play(190)) again.Session!.Add(f);
        Assert.Equal((false, "No ha mejorado"), again.Judge(Full(again)) is { } o ? (o.Good, o.Title) : default);
        again.TakeBack(Full(again));
        Assert.Equal((new GamePlan(60, Auto: false), "1"), (again.Saved("full").Plan, again.Saved("full").Later![Option.MotionBlur]));
    }

    [AvaloniaFact]
    public void What_the_player_changes_by_hand_is_not_blamed_on_the_last_change()
    {
        using var s = Playing();
        var game = Full(s.Hub);
        Play(s, 190);
        Agree(s, ("para", "fluidez"), ("motionBlur", "0"));
        Close(s);
        var window = new GameModel(s.Hub, game, _ => { });
        window.Performance.FeelCommand.Execute("Blurry");
        window.Performance.Advice.First(a => a.Title == "Sube la resolución mínima").ActCommand.Execute(null);
        Assert.Contains("Scale=67", Read(s));
        s.StartGame("Full");
        s.Handheld.Capable = 30; // because of the resolution
        Play(s, 190);
        Assert.Null(s.Hub.Judge(game));
    }
}
