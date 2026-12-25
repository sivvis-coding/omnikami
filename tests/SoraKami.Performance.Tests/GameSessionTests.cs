namespace SoraKami.Performance.Tests;

public class GameSessionTests : InFolder
{
    private sealed class FakeDriver : IAmdDriver
    {
        public DriverState Now = new(new(false, 60), new(false, 80), new(true, 30), new(false, 0));
        public List<DriverState> Writes = [];
        public bool Refuse;
        public int? RefuseCap;
        public bool HideCap, HideRis, Deaf, Halfway;
        public Action Dying = () => { };
        public string GpuName => "Fake";
        public IReadOnlyList<string> Problems => [];
        public DriverState Read() => Deaf ? throw new DriverException("deaf") : Now with { Cap = HideCap ? null : Now.Cap, Ris = HideRis ? null : Now.Ris };
        public (int, int) CapRange() => (15, 1000);
        public void Write(DriverState w)
        {
            Dying();
            if (Refuse || w.Cap is { } c && c.Value == RefuseCap) throw new DriverException("no");
            Writes.Add(w);
            Now = (Halfway ? new(w.Cap) : w).Or(Now);
            if (Halfway) throw new DriverException("no");
        }
        public void Dispose() { }
    }

    private readonly FakeDriver _amd = new();
    private bool _onBattery;
    private DriverGuard Guard() => new(_amd, Path.Combine(_root, "undo.json"));
    private SessionLog Log => new(Path.Combine(_root, "log.jsonl"));

    private GameSession Session(GamePlan plan, DriverGuard? guard = null)
    {
        var s = new GameSession("G", plan, guard ?? Guard(), Log, () => new(_onBattery, "", "", 0, false, 0, _amd.Read(), [], [], null));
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_limit_that_another_program_has_just_put_back_is_not_taken_for_a_choice_when_something_else_changes(bool plugged)
    {
        var was = _amd.Now.Cap;
        var s = Session(new(40));
        Play(s, 40, 20);
        if (!plugged)
        {
            s.Away();
            s.Here();
        }
        _amd.Now = _amd.Now with { Cap = was };
        if (plugged) s.Turn(new(40), null); else s.SetPlan(new(40, Saving: true), limit: false);
        Assert.Equal((true, new Setting(true, 40)), (s.Limits, _amd.Now.Cap!.Value));
    }

    private static readonly GamePlan Sharp = new(60, Driver: new(Ris: new(true, 50)));

    [Fact]
    public void Changing_something_else_leaves_the_limit_where_it_was()
    {
        var s = Session(new(60));
        Play(s, 47, 21);
        s.SetPlan(Sharp, limit: false);
        Assert.Equal((40, new Setting(true, 40), new Setting(true, 50)), (s.State.Cap, _amd.Now.Cap!.Value, _amd.Now.Ris!.Value));
        Assert.Equal((true, 0), (s.State.Stats.Frames > 0, s.WithThis.Frames)); // the numbers are still there, but say nothing about it
        s.SetPlan(new(60), limit: false, back: true);
        Assert.Equal((40, new Setting(true, 40), new Setting(true, 30)), (s.State.Cap, _amd.Now.Cap!.Value, _amd.Now.Ris!.Value));
        Assert.True(s.WithThis.Frames > 0);
        s.SetPlan(new(45), limit: false); // unless it is the limit
        Assert.Equal((45, 0), (s.State.Cap, s.State.Stats.Frames));
        Play(s, 35, 21);
        s.SetPlan(new(45, Auto: false), limit: false); // or who looks after it
        Assert.Equal(45, s.State.Cap);
    }

    [Theory, InlineData(6), InlineData(0)] // nobody measures while the panel is open, so nobody has noticed
    public void The_limit_of_another_program_is_only_taken_back_when_the_player_asks_for_one(double seconds)
    {
        var s = Session(new(60));
        Play(s, 60, 11);
        _amd.Now = _amd.Now with { Cap = new(true, 90) };
        Play(s, 80, seconds);
        s.SetPlan(Sharp, limit: false);
        s.SetPlan(new(60), limit: false, back: true);
        Assert.Equal((new Setting(true, 90), false, null), (_amd.Now.Cap!.Value, s.Limits, s.Lately()));
        s.SetPlan(new(60));
        Assert.Equal((new Setting(true, 60), true), (_amd.Now.Cap!.Value, s.Limits));
        Assert.NotNull(s.Lately());
        Assert.Equal(60, s.WithThis.AvgFps, 0); // and what was measured with the other one does not count
    }

    [Theory, InlineData(6), InlineData(0)]
    public void Going_back_to_when_another_program_had_the_limit_gives_it_back(double seconds)
    {
        var s = Session(new(60));
        _amd.Now = _amd.Now with { Cap = new(true, 90) };
        Play(s, 80, seconds);
        Limited(40, 40, ours: true, limit: false);
        Limited(30, 30, ours: true, limit: false);
        Limited(40, 40, ours: true, limit: false, back: true); // step by step
        Limited(60, 90, ours: false, limit: false, back: true);

        Limited(40, 40, ours: true, limit: false);
        Limited(60, 60, ours: true, limit: false); // somebody has now said yes to this one
        Limited(30, 30, ours: true, limit: false);
        Limited(60, 60, ours: true, limit: false, back: true);

        _amd.Now = _amd.Now with { Cap = new(true, 90) };
        Limited(60, 60, ours: true, limit: true); // or has asked for it
        Limited(40, 40, ours: true, limit: false);
        Limited(60, 60, ours: true, limit: false, back: true);

        Limited(40, 40, ours: true, limit: false);
        _amd.Now = _amd.Now with { Cap = new(true, 70) }; // the last one to touch it is another program
        Limited(60, 70, ours: false, limit: false, back: true);

        void Limited(int plan, int now, bool ours, bool limit, bool back = false)
        {
            s.SetPlan(new(plan), limit, back);
            Assert.Equal((new Setting(true, now), ours), (_amd.Now.Cap!.Value, s.Limits));
        }
    }

    [Fact]
    public void What_is_measured_after_a_change_is_not_mixed_with_what_came_before()
    {
        var s = Session(new(60, Auto: false));
        Play(s, 47, 21);
        s.SetPlan(new(60, Auto: false)); // nothing changes
        Assert.Equal(47, s.WithThis.AvgFps, 0);
        s.SetPlan(new(40, Auto: false));
        Assert.Equal(0, s.WithThis.Frames);
        Play(s, 40, 11);
        Assert.Equal(40, s.WithThis.AvgFps, 0);
        Assert.InRange(s.Overall.AvgFps, 41, 46);
        s.SetPlan(new(60, Auto: false), limit: false, back: true);
        Assert.Equal(47, s.WithThis.AvgFps, 0); // taken back, what was measured before is about how it is now
        s.SetPlan(new(60, Auto: false), limit: false); // it was not as the plan says, or nobody would be asking for the same
        Assert.Equal(0, s.WithThis.Frames);
    }

    [Fact]
    public void Each_limit_is_measured_by_itself()
    {
        var s = Session(new(60));
        Play(s, 47, 16); // three windows, and it comes down
        Play(s, 40, 136);
        var lately = s.Lately()!;
        Assert.Equal((60, 40, 2), (lately.Wanted, lately.Cap, lately.Minutes.Count)); // whole ones
        Assert.All(lately.Minutes, m => Assert.Equal((40, 60), (Math.Round(m.AvgFps), Math.Round(m.Seconds))));
    }

    [Fact]
    public void It_is_too_soon_to_tell_while_the_limit_is_about_to_go_up()
    {
        var s = Session(new(60));
        Play(s, 47, 16);
        Assert.NotNull(s.Lately());
        for (int i = 0; i < 40 * 20; i++) s.Add(new("g", 1, 25, 5, 8, false)); // it could do 125
        Assert.Equal((40, null), (s.State.Cap, s.Lately()));
        for (int i = 0; i < 40 * 50; i++) s.Add(new("g", 1, 25, 5, 8, false));
        Assert.Equal((60, 60), (s.State.Cap, s.Lately()!.Cap));
    }

    [Fact]
    public void Without_the_charger_it_starts_again_from_nothing()
    {
        var s = Session(new(60, Auto: false));
        Play(s, 55, 200);
        Assert.Equal((3, false), (s.Lately()!.Minutes.Count, s.Lately()!.Conditions.OnBattery));
        _onBattery = true;
        Play(s, 40, 130); // it takes a minute at most to notice
        Assert.All(s.Lately()!.Minutes, m => Assert.Equal(40, m.AvgFps, 0));
        Assert.Equal((1, true), (s.Lately()!.Minutes.Count, s.Lately()!.Conditions.OnBattery));
        _onBattery = false;
        Assert.Empty(s.Lately()!.Minutes);
    }

    [Fact]
    public void A_driver_that_does_not_answer_is_no_reason_to_stop_measuring()
    {
        var s = Session(new(null));
        _amd.Deaf = true;
        Play(s, 50, 70);
        Assert.Equal((50, null), (Math.Round(s.State.Stats.AvgFps), s.Lately()));
        _amd.Deaf = false;
        Assert.Single(s.Lately()!.Minutes);
        _amd.Deaf = true;
        Assert.Single(s.Lately()!.Minutes); // as far as anybody knows, nothing has changed
        _amd.Deaf = false;
        _amd.Dying = () => _amd.Deaf = true; // it does it, and then it says nothing
        s.SetPlan(Sharp, limit: false);
        Assert.Equal((null, 50), (s.Failed, _amd.Now.Ris!.Value.Value));
    }

    [Fact]
    public void An_option_that_cannot_be_read_does_not_stop_the_rest()
    {
        var s = Session(Sharp);
        _amd.HideRis = true;
        s.SetPlan(new(60), limit: false, back: true);
        Assert.Contains("El driver no me deja leer", s.Failed);
        Play(s, 47, 21);
        Assert.Equal(new Setting(true, 40), _amd.Now.Cap);
        _amd.HideRis = false;
        s.SetPlan(new(60), limit: false, back: true);
        Assert.Equal((null, new Setting(true, 30)), (s.Failed, _amd.Now.Ris!.Value));
    }

    [Fact]
    public void Knows_what_somebody_else_has_changed_since()
    {
        var guard = Guard();
        guard.Write(new(Ris: new(true, 30), Afmf: new(true, 0))); // the first one was already so
        guard.Write(new(new(true, 60)));
        Assert.Equal(new(), guard.Theirs(_amd.Now));
        _amd.Now = _amd.Now with { Ris = new(false, 30), Rsr = new(true, 80) };
        Assert.Equal(new(Ris: new(false, 30)), guard.Theirs(_amd.Now)); // nobody had said anything about RSR
        guard.Write(new(Ris: new(true, 50)));
        Assert.Equal((new(), new()), (guard.Theirs(_amd.Now), guard.Theirs(new()))); // what cannot be read, nobody knows
        _amd.Refuse = true;
        Assert.Throws<DriverException>(() => guard.Write(new(Ris: new(true, 70))));
        Assert.Equal(new(), guard.Theirs(_amd.Now)); // it does not obey, and that is another thing
        _amd.Now = _amd.Now with { Ris = new(true, 70) };
        Assert.Equal(new(Ris: new(true, 70)), guard.Theirs(_amd.Now));
    }

    [Fact]
    public void What_the_driver_did_before_it_stopped_obeying_is_ours_too()
    {
        var (before, guard) = (_amd.Now, Guard());
        _amd.Halfway = true; // it takes the limit and nothing else
        Assert.Throws<DriverException>(() => guard.Write(new(new(true, 40), new(true, 80))));
        Assert.Equal((new(true, 40), new()), (_amd.Now.Cap!.Value, guard.Theirs(_amd.Now)));
        Assert.Equal(new(new(true, 90)), guard.Theirs(_amd.Now with { Cap = new(true, 90) }));
        _amd.Halfway = false;
        Assert.True(guard.Restore());
        Assert.Equal((before, new()), (_amd.Now, guard.Theirs(_amd.Now))); // and now nothing is ours
    }

    [Fact]
    public void What_was_already_so_is_also_known_when_the_driver_refuses_the_rest()
    {
        var guard = Guard();
        _amd.Refuse = true;
        Assert.Throws<DriverException>(() => guard.Write(new(new(true, 60), Ris: new(true, 30)))); // RIS was already so
        _amd.Now = _amd.Now with { Ris = new(false, 30) };
        Assert.Equal(new(Ris: new(false, 30)), guard.Theirs(_amd.Now));
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void Of_a_plan_what_somebody_else_has_changed_is_not_left(bool all)
    {
        var plan = new GamePlan(60, true, new(Ris: new(true, 50), Afmf: new(true, 0)));
        Assert.Same(plan, plan.Without(new(new(true, 90), Rsr: new(true, 80))));
        Assert.Equal(plan with { Driver = all ? null : new(Afmf: new(true, 0)) }, plan.Without(new(Ris: new(true, 40), Afmf: all ? new(false, 0) : null)));
        Assert.Equal(new(60), new GamePlan(60).Without(new(Ris: new(true, 50))));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Gives_back_the_last_thing_that_somebody_else_had_put(bool sameAsOurs)
    {
        var guard = Guard();
        guard.Write(new(new(true, 60), Ris: new(true, 50)));
        var theirs = sameAsOurs ? new Setting(true, 50) : new(true, 80);
        _amd.Now = _amd.Now with { Cap = new(true, 90), Ris = theirs };
        guard.Write(new(new(true, 40), Ris: new(true, 20)));
        guard.Write(new(new(true, 30)));
        Assert.True(guard.Restore());
        Assert.Equal((new(true, 90), sameAsOurs ? new(true, 30) : theirs), (_amd.Now.Cap!.Value, _amd.Now.Ris!.Value));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void What_somebody_else_has_changed_is_no_longer_ours_to_put_back(bool nothingNew)
    {
        var guard = Guard();
        guard.Write(new(Ris: new(false, 30))); // it was on
        _amd.Now = _amd.Now with { Ris = new(true, 30) }; // and they want it,
        guard.Write(new(Rsr: nothingNew ? _amd.Now.Rsr : new(true, 80)));
        _amd.Now = _amd.Now with { Ris = new(false, 30) }; // or not
        Assert.True(guard.Restore());
        Assert.Equal(new(new(false, 60), new(false, 80), new(false, 30), new(false, 0)), _amd.Now);
    }

    [Fact]
    public void What_could_not_go_back_does_as_soon_as_the_driver_obeys()
    {
        var s = Session(Sharp);
        _amd.Refuse = true;
        s.SetPlan(new(60), limit: false, back: true);
        Assert.Equal(("no", 50), (s.Failed, _amd.Now.Ris!.Value.Value));
        _amd.Refuse = false;
        s.SetPlan(new(30)); // something else, by hand
        Assert.Equal((null, new(true, 30), new(true, 30)), (s.Failed, _amd.Now.Cap!.Value, _amd.Now.Ris!.Value));
        _amd.Now = _amd.Now with { Ris = new(true, 70) };
        s.SetPlan(new(40, Driver: new(Ris: new(true, 20))));
        s.SetPlan(new(40)); // nobody has asked for anything to go back this time
        Assert.Equal(new Setting(true, 20), _amd.Now.Ris!.Value);
    }

    [Fact]
    public void What_was_left_behind_goes_back_when_the_next_one_starts()
    {
        Session(Sharp); // the driver did not obey when it ended, nor when the app started again
        Session(new(40));
        Assert.Equal((new(true, 40), new(true, 30)), (_amd.Now.Cap!.Value, _amd.Now.Ris!.Value));
    }

    [Fact]
    public void Nobody_knows_how_a_plan_runs_that_somebody_else_has_changed()
    {
        var s = Session(Sharp with { Auto = false });
        Play(s, 50, 130);
        Assert.Equal(2, s.Lately()!.Minutes.Count);
        _amd.Now = _amd.Now with { Ris = new(false, 50) };
        Assert.Null(s.Lately());
        Play(s, 40, 70);
        _amd.Now = _amd.Now with { Ris = new(true, 50) };
        Assert.All(s.Lately()!.Minutes, m => Assert.Equal(50, m.AvgFps, 0)); // only while it was as the plan says
        Assert.Equal(2, s.Lately()!.Minutes.Count);
    }

    [Fact]
    public void Scaled_by_the_driver_it_runs_in_another_way_although_the_plan_says_nothing_about_it()
    {
        var s = Session(Sharp with { Auto = false });
        Play(s, 50, 130);
        _amd.Now = _amd.Now with { Rsr = new(true, 80) }; // in the panel of AMD
        Assert.Empty(s.Lately()!.Minutes);
        Play(s, 58, 70);
        Assert.Equal(58, Assert.Single(s.Lately()!.Minutes).AvgFps, 0);
        _amd.Now = _amd.Now with { Rsr = null }; // it cannot be read for a while
        s.SetPlan(new(60, false, new(Ris: new(true, 80))), limit: false);
        s.SetPlan(Sharp with { Auto = false }, limit: false, back: true);
        Play(s, 58, 120);
        Assert.Equal((3, 58, true), (s.Lately()!.Minutes.Count, Math.Round(s.Lately()!.Minutes[^1].AvgFps), s.Lately()!.Conditions.Driver.Rsr!.Value.On));
        _amd.Now = _amd.Now with { Rsr = new(false, 80) };
        Assert.Equal((2, 50, false), (s.Lately()!.Minutes.Count, Math.Round(s.Lately()!.Minutes[^1].AvgFps), s.Lately()!.Conditions.Driver.Rsr!.Value.On));
        s.SetPlan(new(60, false, new(Rsr: new(true, 80))), limit: false); // and if it was asked for here, it counts from the first moment
        Play(s, 58, 65);
        Assert.Single(s.Lately()!.Minutes);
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
        s.SetPlan(new(30, Driver: new(Ris: new(true, 50)))); // whatever is done meanwhile
        s.End();
        Assert.True(Guard().Changed);
        _amd.HideCap = false;
        Guard().Restore();
        Assert.Equal(before, _amd.Now);
        Assert.False(Guard().Changed);
    }

    [Fact]
    public void Nothing_to_put_back_is_not_a_problem() => Assert.True(new DriverGuard(_amd, Path.Combine(_root, "nowhere", "undo.json")).Restore());

    [Fact]
    public void Without_a_place_for_the_way_back_the_driver_is_left_alone()
    {
        File.WriteAllText(Path.Combine(_root, "file"), "");
        var before = _amd.Now;
        var s = Session(new(30), new(_amd, Path.Combine(_root, "file", "undo.json")));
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
        var s = Session(new(null, Free: true));
        Assert.False(_amd.Now.Cap!.Value.On);
        s.End();
        Assert.Equal(new Setting(true, 45), _amd.Now.Cap);
    }

    [Fact]
    public void The_one_that_was_there_stays_until_somebody_asks()
    {
        _amd.Now = _amd.Now with { Cap = new(true, 45) };
        var s = Session(new());
        Assert.Equal((new Setting(true, 45), 45, false), (_amd.Now.Cap!.Value, s.State.Cap, s.Limits));
        Assert.StartsWith("Ya tenías puesto un límite", s.State.Message);
        s.SetPlan(new(Auto: false), limit: false);
        s.SetPlan(new(Auto: false, Driver: new(Ris: new(true, 50))), limit: false);
        Assert.True(_amd.Now.Cap!.Value.On);
        s.SetPlan(new GamePlan().At(null));
        Assert.Equal((false, true), (_amd.Now.Cap!.Value.On, s.Limits));
        s.End();
        Assert.Equal(new Setting(true, 45), _amd.Now.Cap);
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Going_back_to_not_having_asked_brings_it_back(bool limit)
    {
        _amd.Now = _amd.Now with { Cap = new(true, 60) };
        var s = Session(new(40));
        Assert.Equal(new Setting(true, 40), _amd.Now.Cap);
        s.SetPlan(new(), limit, back: true);
        Assert.Equal((new Setting(true, 60), 60, false), (_amd.Now.Cap!.Value, s.State.Cap, s.Limits));
    }

    [Fact]
    public void What_was_left_by_a_crash_is_not_taken_for_theirs()
    {
        Session(new(40)); // never ended
        var s = Session(new());
        Assert.Equal((false, true), (_amd.Now.Cap!.Value.On, s.Limits));
    }

    [Fact]
    public void On_another_screen_the_steps_are_others()
    {
        var s = Session(new(60));
        s.OnScreen(60);
        Assert.Equal(new Setting(true, 60), _amd.Now.Cap);
        Play(s, 47, 21);
        Assert.Equal(new Setting(true, 30), _amd.Now.Cap); // 40 does not divide 60
        s.OnScreen(60);
        Assert.Equal(30, _amd.Now.Cap!.Value.Value);
        s.OnScreen(120);
        Assert.Equal(60, _amd.Now.Cap!.Value.Value);
    }

    [Fact]
    public void Another_screen_is_no_reason_to_touch_the_limit_of_somebody_else()
    {
        var s = Session(new(40));
        _amd.Now = _amd.Now with { Cap = new(true, 30) }; // and nothing is being measured
        s.OnScreen(60);
        Assert.Equal((new Setting(true, 30), false), (_amd.Now.Cap!.Value, s.Limits));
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

    [Theory] // before the driver has done it, or after
    [InlineData(false, false)] [InlineData(true, false)] [InlineData(false, true)] [InlineData(true, true)]
    public void Dying_in_the_middle_of_a_second_change_does_not_lose_the_way_back(bool done, bool notAtOnce)
    {
        var before = _amd.Now;
        var guard = Guard();
        guard.Write(new(new(true, 60)));
        _amd.Dying = () => { if (done) _amd.Now = _amd.Now with { Cap = new(true, 40) }; throw new InvalidOperationException("the power goes off"); };
        Assert.Throws<InvalidOperationException>(() => guard.Write(new(new(true, 40))));
        _amd.Dying = () => { };
        if (notAtOnce)
        {
            Guard().Write(new()); // the game is still open
            _amd.HideCap = true;
            Assert.False(Guard().Restore());
            _amd.HideCap = false;
        }
        Assert.True(Guard().Restore()); // the app opens again
        Assert.Equal(before, _amd.Now);
    }

    [Fact]
    public void Nor_does_a_driver_that_refuses_and_then_says_nothing()
    {
        var (before, guard) = (_amd.Now, Guard());
        guard.Write(new(new(true, 60)));
        _amd.Dying = () => { _amd.Deaf = true; throw new DriverException("no"); };
        Assert.Throws<DriverException>(() => guard.Write(new(new(true, 40))));
        (_amd.Dying, _amd.Deaf) = (() => { }, false);
        Assert.True(guard.Restore());
        Assert.Equal(before, _amd.Now);
    }

    [Fact]
    public void What_somebody_else_puts_after_the_driver_has_refused_is_theirs_although_it_was_so_before()
    {
        var guard = Guard();
        guard.Write(new(new(true, 60)));
        _amd.Halfway = true; // it takes the limit and nothing else
        Assert.Throws<DriverException>(() => guard.Write(new(new(true, 40), new(true, 80))));
        _amd.Halfway = false;
        _amd.Now = _amd.Now with { Cap = new(true, 60) };
        Assert.True(guard.Restore());
        Assert.Equal(new Setting(true, 60), _amd.Now.Cap);
    }

    [Fact]
    public void Stops_fighting_if_another_program_moves_the_limit()
    {
        var s = Session(new(60));
        _amd.Now = _amd.Now with { Cap = new(true, 50) };
        Play(s, 35, 40);
        Assert.Equal((new Setting(true, 50), 50), (_amd.Now.Cap!.Value, s.State.Cap));
        Play(s, 35, 1);
        s.End();
        Assert.Equal(new Setting(true, 50), _amd.Now.Cap); // it was not ours any more
    }

    [Fact]
    public void Once_the_limit_is_of_somebody_else_it_stays_so_whatever_they_put_later()
    {
        var s = Session(new(60));
        _amd.Now = _amd.Now with { Cap = new(true, 90) }; // in the panel of AMD
        Play(s, 60, 6);
        Assert.False(s.Limits); // it has noticed, and has told the player that it leaves it alone
        _amd.Now = _amd.Now with { Cap = new(true, 60) }; // they think again
        Play(s, 60, 6);
        s.End();
        Assert.Equal(new Setting(true, 60), _amd.Now.Cap);
    }

    [Fact]
    public void After_the_driver_has_refused_the_limit_of_somebody_else_is_still_theirs()
    {
        var s = Session(new(60));
        _amd.Refuse = true;
        s.SetPlan(new(60, Driver: new(Ris: new(true, 50))), limit: false);
        Assert.Equal("no", s.Failed);
        _amd.Refuse = false;
        _amd.Now = _amd.Now with { Cap = new(true, 90) }; // so they do it themselves
        s.SetPlan(new(60, Driver: new(Ris: new(true, 50))), limit: false);
        Assert.Equal((new Setting(true, 90), false), (_amd.Now.Cap!.Value, s.Limits));
    }

    [Fact]
    public void Tells_the_player_why_it_stopped()
    {
        var s = Session(new(60));
        Play(s, 60, 11); // in the middle of the game, so it is not because the player has come to it
        _amd.Now = _amd.Now with { Cap = new(false, 60) };
        for (int i = 0; i < 3; i++)
        {
            Play(s, 60, 6);
            Assert.StartsWith("Otro programa", s.State.Message); // for as long as it is so
            Assert.Null(s.State.Cap);
        }
        s.SetPlan(Sharp, limit: false);
        Assert.StartsWith("Otro programa", s.State.Message);
        Assert.Null(s.Lately()); // nor could it tell how the game runs with one limit and with another
        s.SetPlan(new(60)); // choosing again takes it back
        Assert.Equal((true, ""), (_amd.Now.Cap!.Value.On, s.State.Message));
    }

    [Fact]
    public void A_driver_that_refuses_does_not_stop_the_measuring()
    {
        _amd.Refuse = true;
        var s = Session(new(60));
        Assert.Equal(("no", "no", null), (s.State.Message, s.Failed, s.State.Cap)); // nobody limits it
        Play(s, 50, 6);
        Assert.Equal((50, null, "no"), (Math.Round(s.State.Stats.AvgFps), s.Lately(), s.State.Message));
        _amd.Refuse = false;
        s.SetPlan(new(60), limit: false);
        Assert.Equal((null, "", new Setting(true, 60)), (s.Failed, s.State.Message, _amd.Now.Cap!.Value));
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

    private static readonly Setting None = new(true, 1000);

    [Fact]
    public void Ten_times_that_the_game_brings_back_the_limit_of_before_ours_goes_in_again()
    {
        _amd.Now = _amd.Now with { Cap = None };
        var s = Session(new(40));
        for (int i = 0; i < 10; i++)
        {
            s.Away();
            _amd.Now = _amd.Now with { Cap = None }; // by whoever has a profile for this game
            Play(s, 56, 6);
            Assert.Equal((new Setting(true, 40), true), (_amd.Now.Cap!.Value, s.Limits));
            Assert.Equal(("Otro programa había quitado el límite de 40 al volver al juego. Lo he puesto otra vez.", 0), (s.State.Message, s.State.Stats.Frames));
            Play(s, 40, 11);
            Assert.Equal((40, ""), (Math.Round(s.State.Stats.AvgFps), s.State.Message));
        }
        Assert.InRange(s.Overall.AvgFps, 40, 42); // the windows without it do not count
        s.End();
        Assert.Equal(None, _amd.Now.Cap);
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Whoever_insists_or_puts_another_one_keeps_it(bool insists)
    {
        _amd.Now = _amd.Now with { Cap = None };
        var s = Session(new(40));
        s.Away();
        var theirs = insists ? None : new(true, 90);
        _amd.Now = _amd.Now with { Cap = theirs };
        Play(s, 56, 6);
        Assert.Equal(insists, s.Limits);
        _amd.Now = _amd.Now with { Cap = theirs };
        Play(s, 56, 6);
        s.Away();
        Play(s, 56, 11); // nor when they come again
        Assert.Equal((theirs, false), (_amd.Now.Cap!.Value, s.Limits));
        Assert.StartsWith("Otro programa ha cambiado el límite", s.State.Message);
        s.End();
        Assert.Equal(theirs, _amd.Now.Cap);
    }

    [Fact]
    public void In_the_middle_of_the_game_it_is_somebody_who_has_chosen_it()
    {
        _amd.Now = _amd.Now with { Cap = None };
        var s = Session(new(40));
        Play(s, 40, 11);
        _amd.Now = _amd.Now with { Cap = None };
        Play(s, 56, 6);
        Assert.Equal((None, false), (_amd.Now.Cap!.Value, s.Limits));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void What_goes_back_is_what_there_was_before_the_first_choice(bool chosenAgain)
    {
        _amd.Now = _amd.Now with { Cap = None };
        var s = Session(new(60));
        Play(s, 60, 11);
        _amd.Now = _amd.Now with { Cap = None }; // with the game in front, that of its profile
        Play(s, 56, 6);
        Assert.False(s.Limits);
        _amd.Now = _amd.Now with { Cap = new(true, 60) }; // and in the panel, ours is back
        if (chosenAgain) s.SetPlan(new(40));
        s.End();
        Assert.Equal((None, false), (_amd.Now.Cap!.Value, Guard().Changed));
    }

    [Fact]
    public void A_game_well_over_the_limit_is_not_doing_as_it_is_told()
    {
        var s = Session(new(40));
        Play(s, 115, 6);
        Assert.Equal((40, false), (s.State.Cap, s.State.Ignored)); // it may not have noticed yet
        Play(s, 115, 5);
        Assert.True(s.State.Ignored);
        s.SetPlan(new(60));
        Assert.False(s.State.Ignored); // another limit, and nobody knows yet
        Play(s, 115, 11);
        Assert.True(s.State.Ignored);
        Play(s, 60, 11);
        Assert.False(s.State.Ignored);
    }

    [Theory, InlineData(30, 33), InlineData(40, 40), InlineData(60, 50)]
    public void A_limit_is_never_exact(int limit, double fps)
    {
        var s = Session(new(limit, Auto: false));
        Play(s, fps, 21);
        Assert.False(s.State.Ignored);
    }

    [Fact]
    public void Says_how_the_game_has_the_screen_as_it_is_now()
    {
        var s = Session(new(40));
        Play(s, 40, 6);
        Assert.Equal(ScreenMode.Unknown, s.State.Screen);
        foreach (var mode in new[] { ScreenMode.Window, ScreenMode.Exclusive })
        {
            for (int i = 0; i < 420; i++) s.Add(new("g", 1, 25, 5, 24, false, mode));
            Assert.Equal(mode, s.State.Screen);
        }
    }

    [Fact]
    public void Once_seen_to_escape_in_a_window_it_stays_seen()
    {
        var s = Session(new(40));
        void Run(double fps, ScreenMode mode, double seconds = 11) { for (double t = 0; t < seconds * 1000; t += 1000 / fps) s.Add(new("g", 1, 1000 / fps, 5, 5, false, mode)); }
        Run(115, ScreenMode.Unknown);
        Assert.Equal((true, false), (s.State.Ignored, s.Escapes)); // nobody knows why
        Run(115, ScreenMode.Window);
        Assert.True(s.Escapes);
        Run(40, ScreenMode.Window);
        Assert.Equal((false, true), (s.State.Ignored, s.Escapes));
        Run(40, ScreenMode.Exclusive);
        Assert.False(s.Escapes);
        Run(115, ScreenMode.Window);
        s.SetPlan(new(60));
        Assert.False(s.Escapes);
    }

    [Fact]
    public void Nobody_ignores_a_limit_that_is_not_there()
    {
        var s = Session(new(null, Free: true));
        Play(s, 115, 21);
        Assert.False(s.State.Ignored);
        s = Session(new(40));
        _amd.Now = _amd.Now with { Cap = new(true, 1000) }; // another program
        Play(s, 115, 31);
        Assert.Equal((false, false), (s.State.Ours, s.State.Ignored));
    }
}
