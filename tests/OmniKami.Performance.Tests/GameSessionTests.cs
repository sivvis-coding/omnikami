namespace OmniKami.Performance.Tests;

public class GameSessionTests
{
    private sealed class FakeDriver : IAmdDriver
    {
        public DriverState Now = new(new(false, 60), new(false, 80), new(true, 30), new(false, 0));
        public List<DriverState> Writes = [];
        public bool Refuse;
        public int? RefuseCap;
        public bool HideCap;
        public string GpuName => "Fake";
        public IReadOnlyList<string> Problems => [];
        public DriverState Read() => HideCap ? Now with { Cap = null } : Now;
        public (int, int) CapRange() => (15, 1000);
        public void Write(DriverState w) { if (Refuse || w.Cap is { } c && c.Value == RefuseCap) throw new DriverException("no"); Writes.Add(w); Now = w.Or(Now); }
        public void Dispose() { }
    }

    private readonly string _dir = Directory.CreateTempSubdirectory("ok").FullName;
    private readonly FakeDriver _amd = new();
    private DriverGuard Guard() => new(_amd, Path.Combine(_dir, "undo.json"));
    private SessionLog Log => new(Path.Combine(_dir, "log.jsonl"));

    private GameSession Session(GamePlan plan, DriverGuard? guard = null)
    {
        var s = new GameSession("G", plan, guard ?? Guard(), Log, () => new(false, "", "", 0, false, 0, _amd.Now, [], [], null));
        s.Start();
        return s;
    }
    private static void Play(GameSession s, double fps, double seconds)
    {
        for (double t = 0; t < seconds * 1000; t += 1000 / fps) s.Add(new("g", 1, 1000 / fps, 5, 1000 / fps * .97, false));
    }

    [Fact]
    public void Holds_the_choice_lowers_it_when_needed_and_leaves_the_driver_as_it_was()
    {
        var before = _amd.Now;
        var s = Session(new(60));
        Assert.Equal(new Setting(true, 60), _amd.Now.Cap);
        Play(s, 47, 21);
        Assert.Equal(new Setting(true, 40), _amd.Now.Cap);
        s.End();
        Assert.Equal(before, _amd.Now);
        Assert.False(Guard().Changed);
    }

    [Fact]
    public void Turning_on_an_option_keeps_the_limit_that_was_found_and_a_new_target_starts_again()
    {
        var s = Session(new(60));
        Play(s, 47, 21);
        s.SetPlan(new(60, Driver: new(Ris: new(true, 50))));
        Assert.Equal(40, s.State.Cap);
        Assert.Equal(new Setting(true, 40), _amd.Now.Cap);
        Assert.Equal(new Setting(true, 50), _amd.Now.Ris);
        s.SetPlan(new(45));
        Assert.Equal((45, 0), (s.State.Cap, s.State.Stats.Frames));
    }

    [Fact]
    public void What_is_measured_after_a_change_is_not_mixed_with_what_came_before()
    {
        var s = Session(new(60, Auto: false));
        Play(s, 47, 21);
        s.SetPlan(new(60, Auto: false)); // nothing changes
        Assert.Equal(47, s.WithThisPlan.AvgFps, 0);
        s.SetPlan(new(40, Auto: false));
        Assert.Equal(0, s.WithThisPlan.Frames);
        Play(s, 40, 11);
        Assert.Equal(40, s.WithThisPlan.AvgFps, 0);
        Assert.InRange(s.Overall.AvgFps, 41, 46);
    }

    [Fact]
    public void A_value_the_driver_refuses_does_not_leave_the_previous_limit_behind()
    {
        var before = _amd.Now;
        var s = Session(new(30));
        _amd.RefuseCap = 20;
        s.SetPlan(new(20));
        Assert.Equal(new Setting(true, 30), _amd.Now.Cap);
        s.End();
        Assert.Equal(before, _amd.Now);
    }

    [Fact]
    public void An_option_that_cannot_be_read_is_put_back_the_next_time()
    {
        var before = _amd.Now;
        var s = Session(new(30));
        _amd.HideCap = true;
        s.End();
        Assert.True(Guard().Changed);
        _amd.HideCap = false;
        Guard().Restore();
        Assert.Equal(before, _amd.Now);
        Assert.False(Guard().Changed);
    }

    [Fact]
    public void Nothing_to_put_back_is_not_a_problem() => new DriverGuard(_amd, Path.Combine(_dir, "nowhere", "undo.json")).Restore();

    [Fact]
    public void Without_a_place_for_the_way_back_the_driver_is_left_alone()
    {
        File.WriteAllText(Path.Combine(_dir, "file"), "");
        var before = _amd.Now;
        var s = Session(new(30), new(_amd, Path.Combine(_dir, "file", "undo.json")));
        Assert.Equal(before, _amd.Now);
        Assert.Contains("no lo toco", s.State.Message);
        Play(s, 60, 6); // and it keeps measuring
        Assert.True(s.State.Stats.Frames > 0);
    }

    [Fact]
    public void Without_auto_the_limit_stays_where_the_player_put_it()
    {
        Play(Session(new(60, Auto: false)), 40, 60);
        Assert.Equal(60, _amd.Now.Cap!.Value.Value);
    }

    [Fact]
    public void No_limit_lifts_the_one_that_was_there()
    {
        _amd.Now = _amd.Now with { Cap = new(true, 45) };
        var s = Session(new(null));
        Assert.False(_amd.Now.Cap!.Value.On);
        s.End();
        Assert.Equal(new Setting(true, 45), _amd.Now.Cap);
    }

    [Fact]
    public void A_crash_is_repaired_the_next_time()
    {
        var before = _amd.Now;
        Session(new(40, Driver: new(Afmf: new(true, 0)))); // never ended
        Assert.True(_amd.Now.Afmf!.Value.On);
        Assert.True(Guard().Changed);
        Guard().Restore();
        Assert.Equal(before, _amd.Now);
    }

    [Fact]
    public void Stops_fighting_if_another_program_moves_the_limit()
    {
        var s = Session(new(60));
        _amd.Now = _amd.Now with { Cap = new(true, 50) };
        Play(s, 35, 40);
        Assert.Equal(50, _amd.Now.Cap!.Value.Value);
        Play(s, 35, 1);
        s.End();
        Assert.Equal(new Setting(true, 50), _amd.Now.Cap); // it was not ours any more
    }

    [Fact]
    public void Tells_the_player_why_it_stopped()
    {
        var s = Session(new(60));
        var said = new List<string>();
        s.Changed += x => said.Add(x.Message);
        _amd.Now = _amd.Now with { Cap = new(false, 60) };
        Play(s, 60, 6);
        Assert.Contains(said, m => m.Contains("Otro programa"));
        s.SetPlan(new(60)); // choosing again takes it back
        Assert.True(_amd.Now.Cap!.Value.On);
    }

    [Fact]
    public void A_driver_that_refuses_does_not_stop_the_measuring()
    {
        _amd.Refuse = true;
        var s = Session(new(60));
        Assert.Equal("no", s.State.Message);
        Play(s, 50, 6);
        Assert.Equal(50, s.State.Stats.AvgFps, 0);
    }

    [Fact]
    public void Works_without_an_AMD_driver()
    {
        var s = new GameSession("G", new(60), null, Log, () => new(false, "", "", 0, false, 0, new(), [], [], null));
        s.Start();
        Play(s, 50, 6);
        s.End();
        Assert.Equal(50, s.State.Stats.AvgFps, 0);
    }

    [Fact]
    public void Only_sessions_long_enough_are_remembered()
    {
        var s = Session(new(null)); Play(s, 60, 60); s.End();
        Assert.Empty(Log.Read("G"));
        s = Session(new(null)); Play(s, 60, 150); s.End(); s.End();
        Assert.Equal(60, Assert.Single(Log.Read("G")).Stats.AvgFps, 0);
    }

    [Fact]
    public void Two_changes_still_go_back_to_the_first_state()
    {
        var before = _amd.Now;
        var g = Guard();
        g.Write(new(Ris: new(true, 50)));
        g.Write(new(Ris: new(false, 50), Afmf: new(true, 0)));
        g.Restore();
        Assert.Equal(before, _amd.Now);
    }
}
