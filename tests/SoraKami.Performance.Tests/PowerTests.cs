using SoraKami.Games;
namespace SoraKami.Performance.Tests;

public class PowerTests : InFolder
{
    private sealed class FakePower : IPower
    {
        public int? Now = 1; // turbo
        public int Watts = 25;
        public bool Refuses;
        public int? Mode() => Now;
        public int WattsOf(int mode) => mode switch { 1 => 25, 2 => 13, _ => 17 };
        public int Least => 7;
        public void Write(int watts) => Watts = Refuses ? throw new PowerException("no") : watts;
        public void Back(int mode) => Watts = WattsOf(mode);
    }

    private readonly FakePower _asus = new();
    private PowerGuard Guard() => new(_asus, Path.Combine(_root, "power.json"));
    private static readonly GamePlan Saving = new(60, Saving: true);

    private GameSession Session(GamePlan plan, (int, int)? enough = null)
    {
        var amd = new Quiet();
        var s = new GameSession("G", plan, new(amd, Path.Combine(_root, "undo.json")), new(Path.Combine(_root, "log.jsonl")),
            () => new(true, "", "", 0, false, 0, amd.Read(), [], [], null), 120, Guard(), enough);
        s.Start();
        return s;
    }

    private sealed class Quiet : IAmdDriver
    {
        private DriverState _now = new(new(false, 60));
        public string GpuName => "";
        public IReadOnlyList<string> Problems => [];
        public DriverState Read() => _now;
        public void Write(DriverState wanted) => _now = wanted.Or(_now);
        public (int, int) CapRange() => (15, 1000);
        public void Dispose() { }
    }

    /// <summary>A game that goes at 60 for as long as it has those watts, and slower with fewer.</summary>
    private void Play(GameSession s, double minutes, int needs, double most = 60)
    {
        for (double t = 0; t < minutes * 60_000;)
        {
            double fps = Math.Min(s.State.Cap ?? 200, _asus.Watts >= needs ? most : most * _asus.Watts / needs * .9), ms = 1000 / fps;
            s.Add(new("g", 1, ms, 5, ms * .7, false));
            t += ms;
        }
    }

    [Theory]
    [InlineData(15)]
    [InlineData(20)]
    [InlineData(3)]
    public void Finds_the_fewest_watts_that_hold_the_limit_and_the_limit_stays(int needs)
    {
        var s = Session(Saving);
        Play(s, 12, needs);
        int found = Math.Max(needs, 7);
        Assert.Equal((found, true, 60, (60, found)), (_asus.Watts, s.State.Found, s.State.Cap, s.Enough));
        s.End();
        Assert.Equal((25, false), (_asus.Watts, Guard().Changed));
    }

    [Fact]
    public void In_a_heavier_place_the_watts_come_back_before_the_limit_goes_down()
    {
        var s = Session(Saving);
        Play(s, 10, needs: 12);
        Play(s, 3, needs: 18);
        Assert.Equal((18, 60), (_asus.Watts, s.State.Cap));
        Play(s, 5, needs: 1, most: 45); // not even with all of them
        Assert.Equal(40, s.State.Cap);
        Assert.True(_asus.Watts <= 25);
    }

    [Fact]
    public void Another_day_it_begins_where_it_was()
    {
        var s = Session(Saving, enough: (60, 14));
        Assert.Equal(15, _asus.Watts);
        s.End();
        Session(Saving with { Target = 40 }, enough: (60, 14)); // that was for another limit
        Assert.Equal(25, _asus.Watts);
    }

    [Fact]
    public void It_never_has_more_than_in_the_mode_of_the_player_nor_touches_anything_unless_asked()
    {
        (_asus.Now, _asus.Watts) = (2, 13);
        var s = Session(Saving, enough: (60, 20));
        Assert.Equal(13, _asus.Watts);
        Play(s, 3, needs: 20);
        Assert.InRange(_asus.Watts, 7, 13); // with a lower limit it may do with fewer
        s.End();
        s = Session(new(60));
        Play(s, 3, needs: 5);
        Assert.Equal((13, false, null), (_asus.Watts, Guard().Changed, s.State.Watts));
    }

    [Fact]
    public void With_another_mode_picked_meanwhile_the_watts_are_of_the_player()
    {
        var s = Session(Saving);
        Play(s, 1, needs: 10);
        (_asus.Now, _asus.Watts) = (0, 17);
        Play(s, 1, needs: 10);
        Assert.Equal((17, null), (_asus.Watts, s.State.Watts));
        s.End();
        Assert.Equal((17, false), (_asus.Watts, Guard().Changed));
    }

    [Fact]
    public void While_the_player_is_in_something_else_all_the_watts_are_back()
    {
        var s = Session(Saving);
        Play(s, 8, needs: 15);
        s.Away();
        Assert.Equal(15, _asus.Watts); // it may be a notice
        s.Here();
        s.Away();
        s.Away(panel: true); // nor is it leaving to open the panel
        s.Away();
        Assert.Equal(15, _asus.Watts);
        s.Away();
        Assert.Equal((25, null, false), (_asus.Watts, s.State.Watts, Guard().Changed));
        for (int i = 0; i < 9; i++) s.Away();
        s.Here();
        Assert.Equal((15, 15, true), (_asus.Watts, s.State.Watts, s.State.Found)); // without looking for them again
        s.Away();
        s.Away();
        s.End();
        Assert.Equal((25, (60, 15)), (_asus.Watts, s.Enough));
    }

    [Fact]
    public void With_another_mode_picked_while_away_it_begins_from_its_watts()
    {
        var s = Session(Saving);
        Play(s, 8, needs: 15);
        s.Away();
        s.Away();
        (_asus.Now, _asus.Watts) = (2, 13);
        s.SetPlan(new(40, Saving: true)); // from somewhere else, and the player is still away
        Assert.Equal((13, false), (_asus.Watts, Guard().Changed));
        s.Here();
        Play(s, 5, needs: 10);
        Assert.InRange(_asus.Watts, 7, 13);
        Assert.NotNull(s.State.Watts);
        s.End();
        Assert.Equal(13, _asus.Watts);
    }

    [Fact]
    public void Turned_off_all_of_them_are_back_at_once()
    {
        var s = Session(Saving);
        Play(s, 3, needs: 10);
        Assert.True(_asus.Watts < 25);
        s.SetPlan(new(60), limit: false);
        Assert.Equal((25, 60, null), (_asus.Watts, s.State.Cap, s.State.Watts));
    }

    [Fact]
    public void What_was_left_by_an_app_that_died_goes_back_and_an_unknown_mode_is_never_changed()
    {
        Assert.True(Guard().Write(10));
        Guard().Restore();
        Assert.Equal((25, false), (_asus.Watts, Guard().Changed));
        _asus.Now = null;
        Assert.Null(Guard().Most);
        Assert.False(Guard().Write(10));
        Assert.Equal((25, false), (_asus.Watts, Guard().Changed));
    }

    [Fact]
    public void If_the_machine_refuses_the_game_goes_on_with_its_limit()
    {
        _asus.Refuses = true;
        var s = Session(Saving);
        Play(s, 1, needs: 10);
        Assert.Equal((60, 25, null, false), (s.State.Cap, _asus.Watts, s.State.Watts, Guard().Changed));
        s.End();
    }

    [Fact]
    public void A_day_with_fewer_watts_is_not_taken_for_a_bad_one()
    {
        Session Day(int day, double capable, int? watts) => new("G", new(2026, 1, day, 0, 0, 0, TimeSpan.Zero), 30, 60, 60,
            FrameStats.Empty with { Frames = 9000, AvgFps = 60, CapableFps = capable }, new(true, "", "", 0, false, 8000, new(), [], [], null, Watts: watts));
        Assert.DoesNotContain("Hoy da para", Diagnosis.Explain(Day(3, 62, 14), [Day(1, 100, null), Day(2, 100, null)]).Summary);
    }
}
