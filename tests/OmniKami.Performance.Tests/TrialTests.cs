using OmniKami.Games;

namespace OmniKami.Performance.Tests;

public class TrialTests
{
    private static FrameStats Ran(double fps, double worst, double stutters, double seconds = 90) =>
        FrameStats.Empty with { Frames = (int)(fps * seconds), Seconds = seconds, AvgFps = fps, Low1Fps = worst, StuttersPerMinute = stutters };
    private static readonly FrameStats Before = Ran(48, 30, 9);

    [Theory]
    [InlineData(40, 38, 0, "Va más fluido")]      // fewer frames, but all alike
    [InlineData(40, 31, 9, "Va más fluido")]
    [InlineData(48, 30, 5, "Va más fluido")]
    [InlineData(55, 31, 9, "Va más fluido")]
    [InlineData(70, 36, 9, "Va más fluido")]      // less even, but better at every moment
    [InlineData(50, 31, 8, "Va igual que antes")] // two minutes are never the same
    [InlineData(46, 29, 11, "Va igual que antes")]
    [InlineData(43, 27.5, 9, "No ha mejorado")]
    [InlineData(48, 26, 9, "No ha mejorado")]
    [InlineData(60, 32, 14, "No ha mejorado")]    // faster, and rougher
    public void Tells_whether_it_runs_better(double fps, double worst, double stutters, string title)
    {
        var said = Trying(Goal.Smoothness).Judge(Ran(fps, worst, stutters))!;
        Assert.Equal((title, title == "Va más fluido"), (said.Title, said.Good));
    }

    [Fact]
    public void Of_a_better_image_it_only_tells_the_cost()
    {
        var trial = Trying(Goal.Image);
        Assert.Equal((true, "No te cuesta fluidez"), Told(Ran(47, 30, 9)));
        Assert.Equal((false, "Mira si te compensa"), Told(Ran(40, 24, 9)));
        (bool, string) Told(FrameStats after) => trial.Judge(after) is { } o ? (o.Good, o.Title) : default;
    }

    [Fact]
    public void Gives_the_numbers_so_that_the_player_can_judge() =>
        Assert.Equal("Antes: 48 FPS, 30 en los peores momentos y 9 tirones por minuto.\nAhora: 40 FPS, 38 en los peores momentos y 1 tirón por minuto.",
            Trying(Goal.Smoothness).Judge(Ran(40, 38, 1.2))!.Text);

    [Fact]
    public void A_moment_of_play_says_nothing()
    {
        Assert.Null(Trying(Goal.Smoothness).Judge(Ran(60, 55, 0, Trial.Enough - 1)));
        Assert.Null(Trial.Of(Change(new(40)), Now, Plan, Ran(48, 30, 9, Trial.Enough - 1)));
    }

    [Fact]
    public void Generated_frames_cannot_be_judged_by_the_real_ones()
    {
        Assert.Null(Trial.Of(Change(new(60, Driver: new(Afmf: new(true, 0)))), Now, Plan, Before));
        Assert.Null(Trial.Of(Change(new(60, Driver: new(Afmf: new(false, 0)))), Now with { Driver = new(Afmf: new(true, 0)) }, Plan, Before));
    }

    [Fact]
    public void What_was_not_to_go_better_is_not_judged() => Assert.Null(Trial.Of(Change(new(40)) with { Goal = Goal.Other }, Now, Plan, Before));

    [Fact]
    public void Knows_what_has_changed_and_how_it_was()
    {
        var one = Trial.Of(Change(new(40), (Option.MotionBlur, "0")), Now, Plan, Before)!;
        Assert.Equal((Goal.Smoothness, Before, Plan), (one.Goal, one.Before, one.Plan));
        Assert.Equal(["Límite de FPS: 60 → 40", "Desenfoque de movimiento: sí → no"], one.What);
        Assert.Equal("1", Assert.Single(one.Set).Value);

        // Another one before anybody has judged it: they go back together, to how it was at the beginning.
        var later = Now with { Target = 40, Settings = Now.Settings.With(new Dictionary<Option, string> { [Option.MotionBlur] = "0" }) };
        var both = Trial.Of(Change(new(30), (Option.MotionBlur, "1"), (Option.RenderScaleMin, "50")), later, new(40), Ran(40, 38, 0), one)!;
        Assert.Equal((Before, Plan), (both.Before, both.Plan));
        Assert.Equal(4 + 1, both.What.Count);
        Assert.Equal([(Option.MotionBlur, "1"), (Option.RenderScaleMin, "25")], both.Set.OrderBy(o => o.Value).Select(o => (o.Key, o.Value)));
    }

    private static readonly GamePlan Plan = new(60);
    private static readonly GameProfile Game = GameProfile.Generic("G", "g.exe", null) with
    {
        Settings = new("%LOCALAPPDATA%/g.ini", SettingsFormat.Ini, new Dictionary<Option, OptionMap>
        {
            [Option.MotionBlur] = new("b", ["0", "1"], On: "1", Off: "0"), [Option.RenderScaleMin] = new("s", Min: 25, Max: 100),
        }),
    };
    private static readonly Situation Now = new(Game, Before, new(Afmf: new(false, 0)), new Dictionary<Option, string> { [Option.MotionBlur] = "1", [Option.RenderScaleMin] = "25" }, 60, [], []);
    private static Proposal Change(GamePlan plan, params (Option Option, string Value)[] set) => new(Goal.Smoothness, plan, set.ToDictionary(s => s.Option, s => s.Value));
    private static Trial Trying(Goal goal) => new(goal, Before, [], Plan, new Dictionary<Option, string>());
}
