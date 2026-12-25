using SoraKami.Performance;

namespace SoraKami.Performance.Tests;

public class TargetKeeperTests
{
    private static FrameStats Going(double fps, double capable) =>
        FrameStats.Empty with { Frames = 200, AvgFps = fps, Low1Fps = fps * .9, CapableFps = capable };

    private static KeeperDecision Repeat(TargetKeeper k, FrameStats s, int times)
    {
        KeeperDecision last = default;
        for (int i = 0; i < times; i++) if ((last = k.Observe(s)).Action != KeeperAction.None) break;
        return last;
    }

    [Fact]
    public void Drops_60_to_40_to_30_when_the_game_cannot_hold_and_stops_there()
    {
        var k = new TargetKeeper(60);
        Assert.Equal(40, Repeat(k, Going(48, 48), 3).Cap);
        Assert.Equal(30, Repeat(k, Going(33, 33), 3).Cap);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(22, 22), 50).Action);
    }

    [Fact]
    public void One_bad_moment_changes_nothing()
    {
        var k = new TargetKeeper(60);
        for (int i = 0; i < 20; i++)
            Assert.Equal(KeeperAction.None, k.Observe(i % 3 == 0 ? Going(45, 45) : Going(60, 70)).Action);
    }

    [Fact]
    public void Goes_back_up_only_with_clear_room_and_never_past_the_choice()
    {
        var k = new TargetKeeper(60);
        Repeat(k, Going(48, 48), 3);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(40, 62), 50).Action); // 62 is not enough room for 60
        Assert.Equal(60, Repeat(k, Going(40, 80), 50).Cap);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(60, 200), 50).Action);
    }

    [Fact]
    public void Waits_longer_each_time_going_up_did_not_work()
    {
        var k = new TargetKeeper(60);
        int WindowsToRaise() { int n = 1; while (k.Observe(Going(40, 80)).Action != KeeperAction.Raise) n++; return n; }
        Repeat(k, Going(48, 48), 3);
        int first = WindowsToRaise();
        Repeat(k, Going(48, 48), 3);
        Assert.True(WindowsToRaise() > first);
    }

    [Fact]
    public void No_limit_never_sets_a_cap()
    {
        var k = new TargetKeeper(null);
        Assert.Null(k.Cap);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(20, 20), 30).Action);
    }

    [Theory]
    [InlineData(45, 40)]
    [InlineData(30, 30)]
    [InlineData(25, 25)]
    public void Custom_targets_fall_to_the_next_even_step(int chosen, int expected)
    {
        var k = new TargetKeeper(chosen);
        Assert.Equal(chosen, k.Cap);
        Repeat(k, Going(18, 18), 3);
        Assert.Equal(expected, k.Cap);
    }

    [Theory]
    [InlineData(100, 90)]
    [InlineData(70, 60)]
    [InlineData(44, 40)]
    [InlineData(33, 30)]
    public void From_120_it_goes_straight_to_what_the_game_holds(double fps, int expected)
    {
        var k = new TargetKeeper(120);
        Assert.Equal(expected, Repeat(k, Going(fps, fps), 3).Cap);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(expected, fps), 50).Action);
    }
}
