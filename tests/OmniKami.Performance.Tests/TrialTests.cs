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
        var said = new Trial(Goal.Smoothness, Before).Judge(Ran(fps, worst, stutters))!;
        Assert.Equal((title, title == "Va más fluido"), (said.Title, said.Good));
    }

    [Fact]
    public void Of_a_better_image_it_only_tells_the_cost()
    {
        var trial = new Trial(Goal.Image, Before);
        Assert.Equal((true, "No te cuesta fluidez"), Told(Ran(47, 30, 9)));
        Assert.Equal((false, "Mira si te compensa"), Told(Ran(40, 24, 9)));
        (bool, string) Told(FrameStats after) => trial.Judge(after) is { } o ? (o.Good, o.Title) : default;
    }

    [Fact]
    public void Gives_the_numbers_so_that_the_player_can_judge() =>
        Assert.Equal("Antes: 48 FPS, 30 en los peores momentos y 9 tirones por minuto.\nAhora: 40 FPS, 38 en los peores momentos y 1 tirón por minuto.",
            new Trial(Goal.Smoothness, Before).Judge(Ran(40, 38, 1.2))!.Text);

    [Fact]
    public void A_moment_of_play_says_nothing()
    {
        Assert.Null(new Trial(Goal.Smoothness, Before).Judge(Ran(60, 55, 0, Trial.Enough - 1)));
        Assert.Null(Trial.Of(Change(new(40)), Now, Ran(48, 30, 9, Trial.Enough - 1)));
        Assert.Equal(new Trial(Goal.Smoothness, Before), Trial.Of(Change(new(40)), Now, Before));
    }

    [Fact]
    public void Generated_frames_cannot_be_judged_by_the_real_ones()
    {
        Assert.Null(Trial.Of(Change(new(60, Driver: new(Afmf: new(true, 0)))), Now, Before));
        Assert.Null(Trial.Of(Change(new(60, Driver: new(Afmf: new(false, 0)))), Now with { Driver = new(Afmf: new(true, 0)) }, Before));
    }

    private static readonly Situation Now = new(GameProfile.Generic("G", "g.exe", null), Before, new(Afmf: new(false, 0)), new Dictionary<Option, string>(), 60, [], []);
    private static Proposal Change(GamePlan plan) => new(Goal.Smoothness, plan, new Dictionary<Option, string>());
}
