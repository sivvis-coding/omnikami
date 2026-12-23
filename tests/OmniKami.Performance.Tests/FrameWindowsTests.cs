using OmniKami.Performance;

namespace OmniKami.Performance.Tests;

public class FrameWindowsTests
{
    private static Frame F(double ms, bool generated = false) => new("g", 1, ms, 0, 0, generated);

    [Fact]
    public void Gives_a_window_every_five_seconds_of_play()
    {
        var w = new FrameWindows();
        var sizes = Enumerable.Range(0, 1100).Select(_ => w.Add(F(10))).Where(x => x is not null).Select(x => x!.Count);
        Assert.Equal([500, 500], sizes);
    }

    [Fact]
    public void Throws_away_what_came_before_a_loading_screen()
    {
        var w = new FrameWindows();
        for (int i = 0; i < 499; i++) Assert.Null(w.Add(F(10)));
        Assert.Null(w.Add(F(3000)));
        for (int i = 0; i < 499; i++) Assert.Null(w.Add(F(10)));
        Assert.NotNull(w.Add(F(10)));
    }

    [Fact]
    public void Generated_frames_do_not_make_the_window_shorter()
    {
        var w = new FrameWindows();
        int n = 0;
        while (w.Add(F(10, generated: n % 2 == 1)) is null) n++;
        Assert.InRange(n, 998, 1000);
    }
}
